AI driven Calculator demo: https://github.com/user-attachments/assets/4849d042-e1ee-4655-903d-516a6a0f5174
# WinUiAuto

Windows UI Automation libraries and tools for capturing, locating, inspecting, and replaying UI elements through reusable node paths.

## Projects

- `UiAutoLib` - native Windows UI Automation and input library for x86 and x64.
- `WinUiAuto.Windows` - packable .NET 10 Windows API (`UiAutomation.Windows`) with native runtime assets.
- `WinUiAutomation.Runtime` - bounded playback and versioned automation skills.
- `WinUiAutomation.McpServer` - standalone JSON-RPC/stdio host for snapshots, locating, actions, screenshots, and skill execution; built separately from the solution.
- `WinUiAutomation.Studio` - WPF recorder, editor, and command-line skill runner.
- `templates\WinUiAutomation.GeneratedApp` - console template for running C# copied from Studio's Generate Code command.
- `Samples\Calculator` - uses AI to create Calculator UI automation for arbitrary math expressions using supported recorded controls, composing them into skills and running them through Studio.
- `UiAutoLib.Tests`, `WinUiAutomation.Runtime.Tests`, `WinUiAutomation.Studio.Tests`, and `WinUiAutomation.GeneratedApp.Tests` - native and managed regression tests, including deterministic runtime and Calculator tests using recorded data and fakes.

## Requirements

- Windows 10 or later
- Visual Studio 2026 or later with **Desktop development with C++**, **.NET desktop development** (including WPF), a Windows SDK, and the MSVC v143 build tools for the commands below
- .NET 10 SDK
- An interactive, unlocked Windows desktop session for UI Automation and MCP use

## Build

From a Visual Studio Developer PowerShell at the repository root, restore the solution, build the native library for both architectures, then build the solution:

```powershell
msbuild .\WinUiAuto.sln /t:Restore /p:Configuration=Release /p:Platform=x64 /m
msbuild .\UiAutoLib\UiAutoLib.vcxproj /t:Build /p:Configuration=Release /p:Platform=Win32 /p:PlatformToolset=v143 /m
msbuild .\UiAutoLib\UiAutoLib.vcxproj /t:Build /p:Configuration=Release /p:Platform=x64 /p:PlatformToolset=v143 /m
msbuild .\WinUiAuto.sln /t:Build /p:Configuration=Release /p:Platform=x64 /p:PlatformToolset=v143 /m
```

The same build sequence is run by [GitHub Actions](.github/workflows/build.yml), followed by native, runtime, Studio, and generated-app tests and NuGet packing. `WinUiAuto.sln` contains the native library, managed API, runtime, Studio, generated-app template, Calculator sample, and test projects. The MCP host is run separately as shown below.

Native projects currently default to Visual Studio 2026's v145 toolset. The explicit v143 override above matches CI and uses the MSVC v143 tools installed alongside Visual Studio 2026; apply it to the solution build as well as the native builds. If using the installed v145 toolset, omit the override consistently. The managed .NET 10 projects require Visual Studio 2026 even when using the older native toolset.

Studio shares the native output folder for x64 and x86 builds. Its clean targets resolve the native DLL path before filtering clean records and leave the shared `UiAutoLib.dll` to the native project, so Visual Studio's per-project **Rebuild All** does not delete it before dependent projects copy it.

## Playback and skill format

`AutomationPlayback` provides bounded locate retries, stable-bounds checks, cancellation, per-task results, and dry-run target validation. Recorded delays are capped at 30 seconds by default. `AutomationSkillRunner` executes versioned `.winui-skill.json` recordings and checks completion assertions after playback. Schema version 2 supports element existence/absence, text/value comparisons, and screenshot-change assertions; version 1 remains readable. See [`WinUiAutomation.Runtime`](WinUiAutomation.Runtime/README.md) for the format, options, and hosting constraints.

## Studio recording workflows

Build the native x64 library and managed solution using the commands above, then launch `WinUiAutomation.Studio.exe` from the solution's x64 Release output. Recording and playback require an interactive, unlocked Windows desktop. In Studio, use **Record** to capture actions, select recorded tasks to inspect their node paths, use **Verify** from the node-path text box's context menu to check a path, and use **Play** to replay the recording.

### 1. Generate and run C# automation

The generated C# sample in [`templates/WinUiAutomation.GeneratedApp/Program.cs`](templates/WinUiAutomation.GeneratedApp/Program.cs) demonstrates a Search-to-Copilot recording. To create or update it:

1. Start Studio and begin a new recording.
2. Left-click the **Search** button.
3. Type `copilot` and press **Return**.
4. Wait for the Copilot app to start.
5. Right-click the taskbar button **Microsoft 365 Copilot - 1 running window pinned**.
6. Left-click **Close window** in the context menu.
7. Click **Stop recording**.
8. Click **C#** and save `WinUiAutomation.GeneratedApp.csproj`. Studio creates the project with a matching `UiAutomation.Windows` NuGet package reference and a complete `Program.cs`, including the recorded method, adapter, interface, and STA entry point. You can reuse a folder: Studio asks before replacing the selected project or `Program.cs` and leaves other files alone. **C#**, **Skill**, and **WinApp** share Windows' last-used folder history, defaulting to your Documents folder.
9. Studio opens the `.csproj` using its Windows file association (normally Visual Studio) and also copies the generated method to the clipboard. Opening the project does not run the recording. Review the source and add custom logic if needed. The generated project requires the .NET 10 SDK; restore downloads the package and its native runtime assets.
10. From the saved project directory, run the generated app:

```powershell
dotnet run --project .\WinUiAutomation.GeneratedApp.csproj -c Release
```

The Search/Copilot targets depend on the Windows version and installed apps, so verify or update the recorded paths on the machine where the automation will run. Review generated code before running: it sends real mouse and keyboard input.

Generated C# waits 250 milliseconds between UI tasks, including mouse, drag, keyboard, and mouse-wheel tasks, without replaying recorded gaps. There is no initial or final task wait. Lookup retries still wait one second between attempts; no cumulative recorded-time scheduler is used. Rebuild and restart Studio after updating the generator, then regenerate the C# code; previously exported code is not updated automatically.

Studio and generated C# replay new wheel recordings at the original screen coordinates, with each signed delta and its timing within the scroll. Keep the window in the same position and use the same display scaling. Re-record older scrolls for this fidelity: older tasks only contain a total delta and reuse the previous target's bounds (or default bounds for the first task). Neither form looks up an empty UI path.

Generated C# rechecks a found element after 200 ms until two consecutive rectangles match. A miss or `UiAutomationException` resets the comparison and waits one second before retrying. All checks share eight attempts per target. At the limit, playback uses the last result, stopping if the element was not found. Lookup exceptions and retries are logged. An exception on the final attempt propagates, as do unrelated exceptions on any attempt.

### 2. Save an automation skill and use it in an AI workflow

Studio's **Skill** button loads or saves versioned automation-skill JSON (`.winui-skill.json`), not a Markdown `SKILL.md` file. The JSON is the executable recording that the repository's runtime and MCP server understand.

1. Record and verify the UI actions as in the first scenario, then stop recording.
2. Click **Skill**. If the top **Node Path** text box contains recorded UI node paths, choose a location to save the recorded UI paths and actions as a `.winui-skill.json` file, such as `SearchCopilot.winui-skill.json`.
3. To load an existing skill, click **Clear** to empty **Node Path**, then click **Skill** and choose a saved `.winui-skill.json` file. Double-clicking **Node Path** uses the same load/save behavior. The **Skill JSON** tab displays the versioned JSON for the recording.
4. Configure an MCP-capable AI client to start the repository's server in the same interactive desktop session. The server command is:

```powershell
dotnet run --project .\WinUiAutomation.McpServer\WinUiAutomation.McpServer.csproj -c Release
```

5. Give the AI client access to the saved JSON. Ask it to review the skill and invoke the MCP `run_skill` tool with the parsed contents of the file as the `skill` parameter. The client must pass the file contents; the MCP server does not automatically load a file by path. The client can first request `get_snapshot` to inspect the current desktop and use `playbackOptions.dryRun` to validate targets without sending input.
6. Check the `run_skill` result and any errors before relying on the workflow. A non-dry run performs real UI actions. Keep the desktop unlocked and review the skill before allowing execution.

The MCP server provides the execution tools; the AI client supplies the model and workflow. See [`WinUiAutomation.McpServer`](WinUiAutomation.McpServer/README.md) for hosting notes and [`WinUiAutomation.Runtime`](WinUiAutomation.Runtime/README.md) for the skill format and playback options.

### 3. Run a saved skill from PowerShell or Command Prompt

An AI client with permission to execute local commands can run Studio as a console skill runner:

Usage: `WinUiAutomation.Studio.exe <path-to-skill.json> [--fast-playback]`.
The optional `--fast-playback` flag reduces the stable-bounds interval from 1,000 ms
to 100 ms while retaining both checks, locate retries, and other playback timing.
The Calculator sample supplies this flag; normal skill playback keeps its defaults.

```powershell
$runner = Start-Process .\x64\Release\WinUiAutomation.Studio.exe -ArgumentList '"C:\skills\SearchCopilot.winui-skill.json"' -NoNewWindow -Wait -PassThru
$runner.ExitCode
```

From an interactive Command Prompt (`cmd.exe`), use `start /wait`:

```cmd
start "" /wait "C:\src\WinUiAuto\x64\Release\WinUiAutomation.Studio.exe" "C:\skills\SearchCopilot.winui-skill.json"
```

Studio remains a GUI-subsystem executable so normal launches do not open an extra console window. Interactive `cmd.exe` does not wait when it is invoked directly; playback output can obscure the prompt that was already displayed, making a keypress appear necessary. `start /wait` waits for playback and cleanup before displaying the next prompt. The empty `""` argument is the window-title placeholder required before a quoted executable path.

Pass exactly one file path ending in `skill.json` (including `.winui-skill.json`). Studio runs it through `AutomationSkillRunner` without opening its WPF window, executing recorded tasks and any completion assertions. The process waits for execution, writes task and assertion statuses and a playback summary to stdout, and writes load or execution errors to stderr. Exit codes are `0` when playback and all completion assertions succeed, `1` for errors, failed tasks or assertions, or cancellation, and `2` for extra arguments in skill-runner mode. With no skill-file argument, Studio opens normally. Clients should wait for the process to exit and capture both output streams.

Each task result is written and flushed as that task completes, before the next task runs, rather than buffered until playback ends. Output includes the action and the target UI element's type and name when available, for example `Task 3: LeftClick on Button "Seven": Succeeded`. Tasks without a target, such as keyboard input, display the action and status without exposing the recorded keystrokes. Native automation is initialized and disposed on the runner's STA main thread. A completion assertion named `Calculator result` also causes the runner to print the located element's name or value; missing result text is an error.

This runner sends real mouse and keyboard input and requires an interactive, unlocked desktop. Review skills before allowing execution. Unlike Studio's GUI **Play**, it also evaluates completion assertions. Use MCP `run_skill` or the runtime API when you need configurable playback options such as dry-run validation.

### 4. Export literal `winapp ui` commands

After recording or loading tasks, click **WinApp** beside **C#** and **Skill**. Studio saves a
`recording.winapp.ps1` script and copies its contents to the clipboard. This export does
not execute the recording. Review the script, then run it with PowerShell 7.3 or later
and a `winapp` installation supporting `ui` (tested with version 0.8.0):

```powershell
pwsh -File .\recording.winapp.ps1
# Override recorded window titles when needed (applies to every task):
pwsh -File .\recording.winapp.ps1 -App Calculator
```

The script emits literal `winapp ui` commands for clicks, double/right clicks, hover,
drag, invoke, wheel scrolling, and balanced keyboard keystrokes/shortcuts. It preserves
recorded delays except keyboard pre-delays, which are capped at 1000 ms by default.
Set `-MaxKeyboardDelayMs 0` to skip keyboard pre-delays, or increase it to preserve longer
recorded waits. Other task delays and `-SubmitDelayMs` are unchanged.
Task comments automatically include the leaf selector (for example,
`# Task 3: LeftClick 'num1Button'`) or readable keyboard input such as `calculator[Enter]`.
Letters reflect recorded Caps Lock/Shift; shortcuts and non-text keys use bracketed names.
This is a key-based preview, not reconstructed layout/IME text; layout-dependent OEM keys
remain named keys. The executable commands retain the original virtual keys.
Comments respect selector omissions and keep multiline labels on a single comment line.
Left-clicks, double-clicks, and hover normally use element selectors directly and act at
the element center. Primary clicks on Chromium YouTube video-tile groups with a retained
exact `ytLockupViewModelHost` class token and nonempty `content-id-` token use exact UIA
invocation instead. A uniquely matched recorded tile may be offscreen in a horizontal
row; its content identity, window, and root constraints remain intact. Missing or
ambiguous tiles and failed invocation stop playback without another video or pointer
fallback. Omitting class matching disables this special handling.
Right-clicks resolve the selected element's live bounds and retain
the recorded pointer offset with `--at`, so a context menu opens at the recorded content
(for example, selected message text) rather than the document center. Failed lookups,
invalid bounds, and offsets outside the live target stop playback before input.
Firefox recordings can end in a native
`MozillaDropShadowWindowClass` menu wrapper that winapp does not expose. When its
AutomationId, menu type, and recorded bounds match its parent menu, export targets that
parent instead. These menu clicks use the live menu bounds plus the recorded offset
with `--at`, preserving the intended item rather than clicking the menu center. Missing
menus, failed lookups, and offsets outside the live menu stop playback; this is not a
fallback for failed selectors. Keep the menu AutomationId enabled when it has no name
or class. Mouse targets prefer AutomationId, then name, with control type, class, and
the nearest identifiable ancestor as filters. Ancestors are resolved by their retained
name, AutomationId, type, and class to a unique live selector before use as `--root`;
raw labels such as `Shortcuts` are not passed as roots. Ambiguous or truncated root
searches are narrowed within a broader recorded ancestor when available. Root and
fallback-target searches first request only two results, avoiding enumeration of up to
1,000 matches just to discover that a broad search needs narrowing. Truncated root probes
are scoped before expanding; searches still expand to 1,000 when necessary to apply
all retained filters. Unique searches do not run a second time. This reduces work for
large, repetitive trees. Each mouse task discovers its current app windows once. If exactly
one matches, root searches, leaf searches, and the action reuse that explicit HWND with
`-w`, avoiding repeated app-wide window discovery. Multiple windows retain `-a` and its
ambiguity checks; no arbitrary window or persistent window cache is used.
Unnamed windows are discovered by their recorded exact window class when no `-App`
override is supplied. Exactly one class match with a usable HWND is required; missing
or ambiguous matches stop playback. Window classes remain available for window
discovery independently of the element class-omission checkbox. A global `-App`
override still applies to every task and is generally unsuitable for cross-app recordings.
When recorded app discovery returns no windows, exports try an exact recorded
window-title/class match against all windows and require exactly one result with
a valid HWND. This handles desktop Copilot when process-first lookup selects a
headless `copilot.exe`. Explicit `-App` overrides, native errors, and ambiguous
app discovery do not use this fallback.
Locating an unnamed window does not recover a meaningful element from a full-screen
input pane: its selector click still targets the pane center, not the recorded location.
Re-record such clicks against an actionable element for coordinate-free replay.
For a target resolved by a scoped search to a live runtime-ID slug, the action uses that
slug, retained type/class filters, and the explicit HWND without resolving `--root` again.
The recorded root still constrains discovery. Plain AutomationId/name targets, non-slug
results, and app-scoped actions retain their root. Winapp still checks action-target
uniqueness and freshness; missing, stale, or ambiguous identities are not substituted.
Primary clicks on Chromium native `MenuItemView` menu commands use
`winapp ui invoke --action invoke` instead of simulated mouse input, avoiding popup
foreground activation. Recorded window/root/type/class constraints still apply;
unsupported invocation or native failures stop playback without a click fallback.
Other clicks, including right-clicks and double-clicks, keep their pointer behavior.
Primary clicks on Chromium YouTube ad buttons (`ytp-skip-ad-button`) prefer the
recorded name over indexed AutomationIds such as `skip-button:2`, unless names
are omitted. They wait up to 7,000 ms for availability before clicking, retaining
window/root/type/class constraints. A missing or not-yet-skippable ad still stops
playback with an explicit error; the task is not silently skipped. Other controls
retain their existing selector preference and do not receive this extra wait.
These optimizations do not reproduce Studio's native path-directed locator:
winapp still performs separate process launches and selector lookups for searches and actions.
Live selector
resolution requires `isOffscreen: false`, so hidden browser-tab trees do not compete
with the visible target. Search failures include the app, ancestor, and native JSON
diagnostic output instead of only an exit code. A confirmed empty ancestor search
(including WinApp's exit-1 JSON no-match result) warns and tries the next farther
recorded ancestor in the same window. The action target must still match uniquely
within the resolved root. If no recorded root can be resolved, or the root or target
remains ambiguous, playback stops rather than selecting the first match. Other CLI
failures are not treated as missing ancestors.
Shell desktop icons instead prefer the
recorded name because their indexed AutomationIds can change with icon ordering. Their
desktop root filter is omitted because winapp can match multiple elements for `1` or
`Desktop`; leaf ambiguity still fails rather than choosing an arbitrary icon. Keep names
enabled for stable desktop icon targeting. The selector-omission checkboxes also
apply to this export; recorded window titles remain available for app targeting.
Taskbar tasks resolve the current Explorer window handle by the recorded shell window
class and use `-w`, because the UIA name `Taskbar` is not a window title. They omit
version-dependent ancestor root filters. Window discovery requires exactly one matching
taskbar and stops on missing or ambiguous windows; `-App` still overrides targeting.
Drags still read live element bounds and calculate coordinates because recordings
contain a displacement, not a destination element selector.
Targets without an exact AutomationId/name can retain recorded `contains:` or
`starts-with:` names, or use class/type filters for unnamed elements. Class-only targets
are searched with their recorded control type and nearest identifiable ancestor when
available; type-only targets require an identifiable ancestor. Selector-omission settings
also apply to these fallback fields. The script searches the current UI, applies the
recorded AutomationId/name/class matching rules, and requires exactly one result with a usable winapp
selector. Missing, ambiguous, or truncated searches stop playback; no coordinate
click fallback is used. Recorded `contains:` window titles use winapp's app-title
substring matching; `starts-with:` window titles require an explicit `-App` override.

Keep the intended app in the foreground on an interactive, unlocked desktop; winapp
can refuse input to background windows. Keyboard tasks use the foreground window
unless `-App` is supplied; recordings starting with keyboard input require `-App`.
When a keyboard task ends in an unmodified Enter, export sends any
preceding keys first, waits, then sends `enter` separately so asynchronous input/search
processing has time to settle. This adds a default 1000 ms submit delay, not recorded
intra-task timing. Set `-SubmitDelayMs 0` to remove the delay, or increase it for slow
search results. A delay does not guarantee application readiness. Standalone Enter also
uses this submit delay; modified Enter and non-final Enter keep their original sequence.
Recorded lock-key states are applied before and after keyboard input. System shortcuts
are not opted into automatically; pass `-AllowSystemKeys` only after reviewing them.
Keyboard layout must match the recording, and left/right modifier distinctions are
not retained by winapp's chord syntax. Normal typing overlap (including releasing Shift
before the letter or pressing the next letter before releasing the previous one) is
exported in key-down order with the modifiers held at each press. Overlapping key
hold/release timing is not preserved; use Skill playback when that timing matters.

Timed drags export as a single `winapp ui drag` using the last sampled displacement,
the delay before the first sample (`--hold-ms`), and the full recorded drag duration
(`--dwell-ms`). WinApp waits that long at the destination in addition to the initial
hold and movement. Each timed drag emits a runtime warning: WinApp approximates
the movement between endpoints and cannot preserve intermediate samples, pauses, or
movement duration. Use C# export or Skill playback for exact timed paths, including
edge-held auto-scroll. Legacy drags retain their 300 ms start/end pauses.

Full node-path positions and arbitrary ancestor chains have no equivalent in winapp;
ambiguous or missing selectors fail instead of selecting an arbitrary match. Unsupported
actions, targets without a usable AutomationId/name, malformed/unbalanced or repeated held keys, and
wheel deltas that are not whole 120-unit notches prevent export with an error. Wheel
scrolling targets the element center rather than the recorded pointer offset and does
not preserve the native wheel-event subdivision. Every CLI failure stops the script.
This export does not include skill completion assertions; retain the Skill workflow
when those checks or full node-path playback are required.

## Calculator expression chat sample

See [`Samples\Calculator`](Samples/Calculator/README.md) for a console host that uses a
configured OpenAI-compatible endpoint by default or local Ollama with `--local`, a
registrable `Modelfile`, and an `evaluate-expression` agent skill. It composes
expression-specific skill JSON from the model's action/name plan and recorded node paths,
then automatically runs Studio without a confirmation prompt or MCP server.

The included Scientific Calculator recording contains digits 0-9, decimal and sign-toggle
controls, arithmetic operators, parentheses, clear, equals, constants, powers, logarithms,
and trigonometric controls. The host loads recordings recursively from `RecordedUiTasks`,
preserves the first recording's two launch tasks, resolves the plan against recorded
controls, and reuses their node paths, offsets, and timing. Unknown controls and invalid
plans are rejected before playback. Recordings are machine-specific and English-language;
review or replace them for your desktop before running the sample.

After building x64 Release Studio, configure a complete OpenAI-compatible Chat Completions
endpoint and run from the repository root:

```powershell
$env:WINUIAUTO_MODEL_API_KEY = "your-api-key"
$env:WINUIAUTO_MODEL_ENDPOINT = "https://api.example.com/v1/chat/completions"
$env:WINUIAUTO_MODEL_NAME = "your-model-name"
dotnet run --project .\Samples\Calculator\Calculator.csproj -- --expression "12+21"
```

All three variables are required unless `--local` is supplied. For local Ollama,
start its service, download the base model, register the sample model, and run:

```powershell
ollama pull qwen3-coder:30b
ollama create calculator-agent -f .\Samples\Calculator\Modelfile
dotnet run --project .\Samples\Calculator\Calculator.csproj -- --local --model calculator-agent --expression "12+21"
```

Omit `--expression` for an interactive prompt. The host prints the returned button
sequence, saves a skill under `GeneratedSkills` in the working directory, and starts
`x64\Release\WinUiAutomation.Studio.exe` (override with `--runner`). It propagates Studio's
exit code; `--timeout-seconds` bounds runner execution (default 300 seconds).

Generated skills require a recorded `CalculatorResults` target and add a completion
assertion that locates it by automation ID without matching its changing display name.
Studio prints the final result, for example `Calculator result: Display is 33`.
This checks that the result element is present and readable, not that the arithmetic is
correct. Do not interact with the desktop during playback.

### Why combine AI with recorded node paths?

This scenario demonstrates a useful division of responsibility for Windows UI
automation: AI interprets a user's intent and chooses an ordered sequence of semantic
controls, while WinUiAuto supplies the trusted, machine-specific node paths and performs
the interaction. The model does not need to know screen coordinates or invent selectors;
it can only request controls that were previously recorded and approved.

This is helpful when:

- users express tasks naturally, without an engineer hand-authoring a separate
  automation script for every expression or variation;
- the same recorded UI targets can be reused across many AI-generated workflows;
- model output can adapt the order and number of clicks while the host preserves the
  recorded selectors, actions, timing, and startup steps;
- generated skills remain inspectable JSON that can be validated, reviewed, logged, and
  replayed through the existing Studio or runtime tooling; and
- new workflows can be prototyped by recording the required controls once, then adding
  prompt rules instead of implementing a new UI locator for each intent.

The recorded library is the safety boundary: the model cannot create a reliable path to
an unrecorded control, and invalid or ambiguous responses are rejected before playback.
Recordings still need to be reviewed for the target Windows version and application,
and AI output should not be treated as proof that the intended result was correct.

## Package

The `UiAutomation.Windows` NuGet package includes the managed API, x86/x64 native
libraries, and the self-contained x64 Studio recorder and skill runner under
`tools\win-x64`, plus a standalone `dotnet new` app template. Studio does not require
a separate .NET installation. The library
targets .NET 10 on Windows; the bundled Studio requires 64-bit Windows and an
interactive, unlocked desktop. Installing the package does not launch Studio or
copy its tools into your application's output directory.

After installing the library in a project, use `dotnet msbuild -t:OpenAutomationStudio`
to launch Studio or `dotnet msbuild -t:ShowAutomationStudioPath` to locate it,
including when using a customized NuGet cache.

To create an app without cloning the repository or building C++ projects:

```powershell
dotnet new install UiAutomation.Windows::0.1.3
dotnet new winui-automation -n MyAutomationApp
Set-Location .\MyAutomationApp
dotnet restore
dotnet msbuild -t:OpenAutomationStudio
```

Click Studio's **C#** button after recording. Replace the starter's entire
`RunGeneratedAutomation` method with the copied method, add logic if needed, and
run `dotnet run -c Release`. The starter supplies the adapter and STA entry point
and initially sends no input. The generated app requires the .NET 10 SDK to build
and the .NET 10 desktop runtime to run. For local, unpublished packages, see the
[package README](WinUiAuto.Windows/README.md#create-an-automation-app-from-the-recorded-c-method).

Build the native libraries first, then publish Studio from a Visual Studio
Developer PowerShell and create the NuGet package:

```powershell
msbuild .\WinUiAutomation.Studio\WinUiAutomation.Studio.csproj /restore /t:Publish /p:Configuration=Release /p:Platform=x64 /p:RuntimeIdentifier=win-x64 /p:SelfContained=true /p:PublishDir=..\artifacts\studio\win-x64\ /p:PlatformToolset=v143 /m
dotnet pack .\WinUiAuto.Windows\UiAutomation.Windows.csproj -c Release -o .\artifacts\packages
```

See the build section above for the v143/v145 toolset choice. See the
[package README](WinUiAuto.Windows/README.md#bundled-studio-recorder-and-skill-runner)
for launching Studio from an installed package.

See [`docs/GETTING-STARTED.md`](docs/GETTING-STARTED.md) for C# and PowerShell examples and [`docs/PUBLISHING.md`](docs/PUBLISHING.md) for release steps.

## Security and permissions

UI automation can read and modify the active desktop. Run tools with the least privilege required, review automation actions before execution, and never place model credentials in source control. See [`SECURITY.md`](SECURITY.md).

## Contributing

Please read [`CONTRIBUTING.md`](CONTRIBUTING.md) before opening an issue or pull request. Changes should build from a clean checkout and should include focused tests or documentation when behavior changes.

## License

This project is licensed under the MIT License. See [`LICENSE`](LICENSE).
