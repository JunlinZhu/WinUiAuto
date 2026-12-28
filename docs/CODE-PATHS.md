# WinUiAuto code paths

This document records the implemented call stacks for recording, playback, skill generation, MCP, and AI-driven execution. `->` means a synchronous call unless a thread or process boundary is shown explicitly.

## 1. Node path recording

### Mouse path capture and task creation

```text
WPF MainWindow.Window_Loaded
  -> UiAutoLib.Init
  -> new UiAutomation.Windows.WinUiAutomation

MainWindow.btnRecord_Click (Record)
  -> MouseEventHandler.Init
	 -> MouseEventHandler.RecorderThread [background STA thread]
	 -> MouseKeyboardHook.StartHook

MouseKeyboardHook callback
  -> MouseEventHandler.MouseMove
	 -> RecorderThread wakes on s_eventRecordNow
		-> UiAutoLib.CaptureUiPath
		   -> WinUiAutomation.CapturePath
			  -> UiAutoLib.dll!CaptureUiPath
				 -> BuildPathToUi.PathFromLeafToRoot
					or BuildPathToUi.PathFromRootToLeaf
				 -> JSON node-path string + screen bounds
		-> MouseEventHandler.s_strUiNodePath

MouseKeyboardHook.LeftMouseUp / RightMouseUp / wheel resolution
  -> MouseEventHandler.CreateUiTask
	 -> UiTreeNode.UiTreeNodesFromString
	 -> new RecordedUiTask(pathNodes, action)
		-> OutlookName
		-> RefreshTargetFieldsFromLastNode
	 -> MainWindow.AddRecordedUi
		-> calculate RecordedGapMs
		-> RecordedUiTask.s_listRecordedUi.Add
		-> UiTreeNode.AddToUiTree
		-> NativeMethods.PostMessage(UpdateTreeView)
		   -> MainWindow.RunOnUiThread
			  -> refresh recorded-task ComboBox and node TreeView
```

Keyboard input follows the hook path independently:

```text
MouseKeyboardHook keyboard callback
  -> KeyboardEventHandler records key pairs
  -> MouseEventHandler.RecorderThread observes pending keys
  -> KeyboardEventHandler.PublishKeyboardInput
	 -> new RecordedUiTask(KeyboardInput, base64, lock states)
	 -> MainWindow.AddRecordedUi
```

The node path is therefore captured by the native UI Automation layer, while the Studio model and tree are built after the input event is converted into a `RecordedUiTask`.

Native hover playback ignores recorded offsets and traces one clockwise circle
around the live rectangle's center over 500 ms, then returns to the center.
The radius is 70% of the available center-to-edge distance, rounded to the
nearest pixel, with a two-pixel minimum where space permits. The cursor stays
centered if no circle fits. WinApp scripts use the CLI's stationary 500 ms hover.

Hover recording starts a two-second timer when an idle mouse captures a changed
element rectangle outside Studio. The timer resets cumulative movement; a hover
task requires 100 pixels of accumulated movement when both dimensions exceed
100 pixels. Otherwise the threshold is `(width + height) * 0.67`, rounded up
to a whole pixel without a cap. Empty rectangles do not trigger a hover.
Movement accumulates `abs(deltaX) + abs(deltaY)` for accepted mouse moves,
not net displacement. The 15-pixel movement filter is unchanged. Insufficient
movement retries after 500 milliseconds, and the same rectangle as the last
hover is suppressed.
Recording a keyboard task, including appending input to an existing keyboard
task, atomically resets cumulative movement to zero without cancelling the hover
timer. Empty keyboard input does not reset movement.

Left-button drags freeze the node path, bounds, and start position at press time.
`MouseMove` records relative positions with monotonic elapsed milliseconds;
`LeftMouseUp` stores these samples and the full press-to-release duration in
`RecordedUiTask.DragGesture`. Repeated stationary positions need no extra samples:
the duration preserves the hold after the final movement. `AddRecordedUi` uses
the press timestamp for the preceding gap and completion time for the next gap.

Top-down capture terminates only when UI Automation confirms element identity; identical wrapper/child bounds do not identify the target. `CaptureUiPath` requires both the path buffer and bounds output pointer. Captured AutomationIds retain their full value; long names and class names still use `contains:` prefixes. WinApp export also resolves AutomationId patterns in older recordings, together with any retained name/class constraints, and rejects ambiguous or truncated searches.

## 2. Playback of recorded node paths from WinUiAutomation.Studio

```text
MainWindow.btnVerify_Click (Play)
  -> VerifyNodePath.StartVerifyThread
	 -> PlayRecordedUiTasks [background STA thread]
		-> copy RecordedUiTask.s_listRecordedUi under lock
		-> RecordedUiTask.ToAutomationTask for each task
		   -> action mapping
		   -> GetJson(removeName/removeClassName/removeAutoId)
		   -> AutomationTask { NodePath, offsets, deltas, delay }
		-> new AutomationPlayback(UiAutoLib.Automation)
		-> AutomationPlayback.Play(tasks, progress, cancellationToken)
		   -> wait initial/task delay
		   -> AutomationPlayback.Locate
			  -> IAutomationDriver.Locate
				 -> WinUiAutomation.Locate
					-> UiAutoLib.dll!LocateUiByPath
					-> UiLocateResult (bounds, state, found)
		   -> WaitForStableBounds
			  -> repeated Locate calls until bounds are stable
		   -> IAutomationDriver.PerformMouseAction or SendKeyboardInput
			  -> WinUiAutomation.PerformMouseAction / SendKeyboardInput
				 -> native MouseTask / KeyboardTask
		   -> PlaybackResult
		-> MainWindow.ScrollToTask for progress
  -> VerifyNodePath finally
	 -> MainWindow.FinishedPlaying
		-> restore Play button and Studio controls
```

Cancellation calls `AutomationPlayback`'s registered `AbortLocate`, which reaches `WinUiAutomation.AbortLocate` and the native `AbortLocateUiByPath` entry point.

Studio playback ignores recorded task gaps. It permits seven locate retries after the initial attempt (eight attempts total), waiting 1,000 ms after a miss or 200 ms after a hit until two consecutive hits have identical bounds. Both kinds of retry share the same attempt limit. A cancellable 250 ms delay separates tasks after the previous task completes, including keyboard input, mouse-wheel actions, timed drags, and failed lookups. There is no inter-task delay before the first task or after the last; the existing initial delay and stable-bounds checks remain unchanged. Saved skills retain their recorded gaps.

Timed drags take `IAutomationDriver.PerformDrag -> WinUiAutomation.PerformDrag ->
UiAutoLib.dll!DragTask -> UiPlayer::DragTimed`. Native replay holds the left button
through the recorded sample times and final dwell, polling cancellation and
releasing the button on completion, cancellation, or input failure. Legacy drags
without a gesture continue through `MouseTask`. Playback starts the next task's
gap after a timed drag finishes rather than deducting the gesture's duration.

When a Chromium `RootView` does not enumerate a recorded `Chrome_WidgetWin_1` menu popup, native lookup checks visible popup HWNDs owned by the live host window. The popup must report the matched `RootView` as its UIA parent. This fallback requires one visible named `MenuItemView` with the recorded menu ancestry; it does not move the pointer or substitute a sibling by position.

When normal path resolution and descendant lookup cannot find the leaf, native `FindUiByPath::FindElement` returns the resolved immediate parent with `S_OK` if the recorded parent and leaf have identical, nonempty `x`, `y`, `w`, and `h` rectangles. The returned rectangle and element state describe the live parent; highlighting uses the fallback color. Missing geometry, unequal rectangles, unresolved intermediate nodes, and cancellation do not use this fallback.

## 3. Generate UI automation C# code and run the generated code

Studio generates a complete NuGet-backed C# console project containing node paths, locate calls, 250 ms inter-task waits, action calls, and failure handling. Recorded gaps are not replayed. The button named `btnGenerateCode` calls `GenerateCSCode`:

```text
MainWindow.btnGenerateCsCode_Click
	-> MainWindow.GenerateCSCode
	 -> stop recording if necessary
	 -> CSharpProjectExporter.GenerateMethod
	 -> for each RecordedUiTask
		-> emit sleep(250) before every task after the first
		-> RecordedUiTask.CreateCSCode
		   -> emit description
		   -> emit node-path raw string
		   -> emit LocateWithRetry (200 ms between bounds checks, 1,000 ms after misses or retryable exceptions, eight attempts total)
		   -> emit Found branch and automation.PerformMouseAction
		   -> emit failure branch and return
	 -> choose a .csproj destination (shared Windows folder history with Skill and WinApp)
	 -> CSharpProjectExporter.WriteProject
		-> embed the recorded method in the NuGet app template's Program.cs
		-> reference the loaded UiAutomation.Windows package version
		-> save Program.cs and .csproj only after confirming any replacements
	 -> Clipboard.SetText(generated C# method)
	 -> Process.Start(.csproj, UseShellExecute = true)
```

The generated method is inserted into a console application's `Program` class and called from its STA `Main` through `WinUiAutomationAdapter`. Studio embeds the shared `templates\\WinUiAutomation.GeneratedApp.NuGet` source and project templates so export works from a published installation without a repository checkout. The project opens in the Windows-associated application; it is not automatically executed. The runtime call stack when the user runs the generated code is:

```text
generated C# method
	 -> new UiAutomation.Windows.WinUiAutomation
	 -> automation.Locate(nodePath, UiLocateOptions)
		-> WinUiAutomation.Locate
		   -> UiAutoLib.dll!LocateUiByPath
		   -> UiLocateResult
	 -> if Found
		-> automation.PerformMouseAction
		   -> WinUiAutomation.PerformMouseAction
			  -> UiAutoLib.dll!MouseTask
	 -> else write failure and return
```

Keyboard tasks emit `automation.SendKeyboardInput`; the native path is `WinUiAutomation.SendKeyboardInput -> UiAutoLib.dll!KeyboardTask`. Studio also copies the generated method to the clipboard for use in existing apps. Export, clipboard, and project-opening failures are shown in an error dialog.

WinApp exports primary clicks on Chromium native `MenuItemView` commands as exact
UIA invocation (`--action invoke`). This retains target constraints without trying
to foreground a menu popup for simulated input. Unsupported invocation and native
failures stop the script; right-clicks, double-clicks, and other controls retain
their existing pointer behavior.

Primary clicks on Chromium YouTube `ytp-skip-ad-button` controls prefer their
recorded exact name when enabled, avoiding indexed AutomationIds. After resolving
the recorded root, `winapp ui wait-for --timeout 7000` waits for that constrained
target before clicking. Omission options still apply. Missing ads and native
failures stop playback explicitly; ambiguous clicks are not permitted and no
unrelated target or optional-action fallback is used.

Primary clicks on Chromium YouTube video-tile groups use exact UIA invocation when
the exact class retains `ytLockupViewModelHost` and a nonempty `content-id-` token.
The scoped selector may resolve a unique offscreen tile in a horizontal row; all
retained identity filters still apply. Other clicks remain visibility-gated. Class
omission disables this handling, and missing/ambiguous matches or native invocation
failures stop playback without substituting another video or pointer action.

WinApp ancestor lookup accepts exit 1 only for a structured, complete zero-match
search result. Window discovery can also recover a successful zero-window app
lookup using one exact recorded title/class match with a valid HWND. Explicit
`-App` overrides, ambiguous app results, and native errors do not trigger this
window fallback. A missing ancestor warns and retries the next farther recorded
ancestor in the same window; scoped leaf matching must still be unique. Missing
all roots, ambiguous targets, and other CLI failures stop the script.

Timed drags emit `automation.PerformDrag` with `UiDragGesture` points and duration;
both generated-app adapters forward this API. WinApp export validates timed gestures
and emits one endpoint drag with the first-sample delay as `--hold-ms` and the full
`DurationMilliseconds` as `--dwell-ms`. A per-task warning flags that intermediate movement, pauses,
and movement duration are approximated; use C# or Skill playback for exact timing.

## 4. Generate SKILL and MCP

### Skill generation

Studio's skill generation path is:

```text
recorded Studio tasks
  -> RecordedUiTask.GetSkillJson
	 -> AutomationSkill.FromSequence
	 -> AutomationSkillJson.Serialize
	 -> .winui-skill.json file via SaveRecordedUiTask
		or clipboard/text preview via btnWinAppDriverCode_Click
```

`AutomationSkillJson` is the durable interchange format. It declares `format`, `schemaVersion`, `tasks`, optional metadata, and optional completion assertions.

Schema version 4 adds `wheelGesture` to targetless wheel tasks. Each point records
screen coordinates, a signed wheel delta, and milliseconds from the first event.
Studio flushes pending events on movement, reversal, button/key input or stop.
Runtime and generated C# send one native event per point. Older tasks keep their
aggregate delta and previous-target offset semantics.

Schema version 3 adds optional `dragGesture` points and duration to drag tasks;
Studio save/load and runtime conversion preserve them. Versions 1 and 2 remain
readable without gestures. Old start/end-only recordings must be re-recorded to
capture missing holds.

### MCP server startup and tool dispatch

The repository does not generate an MCP server from a Studio recording. The MCP host is a separately built executable:

```text
Process entry point
  -> WinUiAutomation.McpServer.Program.Main
	 -> new UiAutomation.Windows.WinUiAutomation
	 -> new StdioMcpServer(automation)
		-> new AutomationSkillRunner(automation)
	 -> StdioMcpServer.Run(Console.In, Console.Out)
		-> read one JSON-RPC line
		-> Handle(line)
		   -> tools/list -> ToolDefinitions
		   -> get_snapshot -> WinUiAutomation.GetSnapshot
		   -> query_snapshot -> WinUiAutomation.QuerySnapshot
		   -> locate -> WinUiAutomation.Locate
		   -> perform_action -> WinUiAutomation.PerformMouseAction
		   -> get_screenshot -> WinUiAutomation.GetScreenshot
		   -> run_skill -> AutomationSkillRunner.RunJson
		-> serialize JSON-RPC response and flush stdout
```

Thus “generate SKILL and MCP” is two separate outputs: Studio creates a skill document; the existing MCP server exposes that document for execution through `run_skill`.

## 5. AI workflow using generated SKILL

The AI client is outside this repository. The implemented repository-side portion of the workflow is:

```text
AI client / agent [external process]
  -> start WinUiAutomation.McpServer
  -> JSON-RPC tools/list
	 <- tool definitions
  -> get_snapshot or query_snapshot
	 -> StdioMcpServer.Handle
	 -> WinUiAutomation.GetSnapshot / QuerySnapshot
	 <- bounded UI structure
  -> AI selects targets and produces win-ui-automation-skill JSON
  -> optional local validation of skill JSON
  -> run_skill { skill, playbackOptions }
	 -> StdioMcpServer.RunSkill
		-> AutomationSkillRunner.RunJson
		   -> AutomationSkillJson.Deserialize + validation
		   -> AutomationSkillRunner.Run
			  -> AutomationPlayback.Play
				 -> Locate node paths with retries
				 -> stable-bounds checks
				 -> native mouse/keyboard input
			  -> completion assertion polling
		   <- SkillRunResult
  <- JSON-RPC response
  -> AI interprets PlaybackResult, assertions, Error, and WasCanceled
  -> AI may request another snapshot or issue a corrected run_skill request
```

Safety and observability hooks in this path are `PlaybackOptions.DryRun`, `AutomationScope` allow-lists, `IAutomationAuditSink`, completion assertions, and the structured `SkillRunResult`. The MCP server itself does not contain an LLM or skill planner; it is the execution boundary used by an external AI client.

## Source entry-point index

- Recording: `WinUiAutomation.Studio\MainWindow.xaml.cs`, `MouseEventHandler.cs`, `KeyboardEventHandler.cs`
- Native path capture/locate: `WinUiAuto.Windows\UiAutomation.cs`, `UIAutoLib\UiAutoLib.cpp`, `UIAutoLib\BuildPathToUi.cpp`
- Studio playback: `WinUiAutomation.Studio\VerifyNodePath.cs`
- Playback engine: `WinUiAutomation.Runtime\AutomationPlayback.cs`
- Skill model and serialization: `WinUiAutomation.Runtime\AutomationSkill.cs`
- Skill execution and assertions: `WinUiAutomation.Runtime\AutomationSkillRunner.cs`
- MCP JSON-RPC host: `WinUiAutomation.McpServer\Program.cs`
- Generated C# template: `templates\WinUiAutomation.GeneratedApp\Program.cs`
