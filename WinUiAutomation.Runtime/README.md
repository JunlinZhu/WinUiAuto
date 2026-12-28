# WinUiAutomation.Runtime

`WinUiAutomation.Runtime` executes recorded or agent-generated Windows UI task sequences without depending on WPF or Studio.

Targets .NET 10 on Windows. Native execution requires an x86 or x64 process,
the matching `UiAutoLib.dll`, and an interactive, unlocked desktop. See the root
[build instructions](../README.md#build). The snippets assume an STA host and
an existing recorded `nodePath` and `cancellationToken`.

## Task playback

```csharp
using UiAutomation.Windows;
using WinUiAutomation.Runtime;

using var automation = new WinUiAutomation();
var playback = new AutomationPlayback(automation);
var sequence = new AutomationSequence
{
	Name = "Open settings",
	Tasks =
	[
		new AutomationTask
		{
			Action = AutomationTaskAction.LeftClick,
			NodePath = nodePath,
			OffsetX = 10,
			OffsetY = 10
		}
	]
};

PlaybackResult result = playback.Play(sequence, cancellationToken: cancellationToken);
```

`PlaybackOptions` controls the initial delay, locate retries, stable-bounds checks, post-action delay, maximum recorded task delay, and same-bounds parent fallback. Recorded task delays are capped at 30 seconds by default so long recorder idle periods do not stall playback. `PlaybackResult` reports each task as succeeded, not found, unstable, or canceled. Use `IAutomationDriver` to test workflows without a live desktop.

Location waits `LocateRetry.Delay` after a miss and 200 ms after a hit until two consecutive hits have identical bounds or `LocateRetry.MaxAttempts` is reached. A miss resets the comparison. A found result still goes through the separate `Stability` checks before input.

Pass `taskCompleted` to `Play` to receive each task result synchronously on the playback thread, before playback advances to the next task. This includes failed and canceled tasks. Callback exceptions propagate to the caller.

`InterTaskDelay` adds a cancellable wait before each task except the first, after the previous task and its callback finish. It defaults to zero and applies to every action and failed lookup. Set `MaximumTaskDelay` to zero to ignore recorded gaps. Studio playback uses these options for fixed 250 ms task spacing and eight locate attempts with 1,000 ms retry waits; other callers keep their existing defaults.

## Versioned skill JSON

`AutomationSkillJson` is the durable interchange format for Studio, runners, and agents. Version 4 adds timed wheel events with absolute screen coordinates. Sequences without timed wheel input still export as version 3. Version 3 adds timed drag gestures; version 2 adds completion assertions. Versions 1 and 2 remain readable with legacy drag behavior. Node paths are embedded JSON arrays, action names are camel-case strings, delays are milliseconds, and keyboard input is explicitly Base64.

```csharp
AutomationSkill skill = AutomationSkill.FromSequence(sequence);
string json = AutomationSkillJson.Serialize(skill);
AutomationSequence loaded = AutomationSkillJson.Deserialize(json).ToSequence();

var runner = new AutomationSkillRunner(automation);
SkillRunResult run = runner.RunJson(json, cancellationToken: cancellationToken);
if (!run.Succeeded)
{
	Console.Error.WriteLine(run.Error?.Message ?? "Playback or completion assertions failed.");
}
```

`RunFile(filePath)` reads skill JSON from disk. `Run(skill, taskCompleted: ...)`
also exposes the per-task callback; file I/O and callback exceptions can propagate
to the host. `SkillRunResult` separates `PlaybackSucceeded`, `AssertionsSucceeded`,
`WasCanceled`, and `Error`; use `Succeeded` to check the complete outcome.

Readers reject unknown formats, versions, and properties rather than silently changing workflow behavior.

```json
{
  "format": "win-ui-automation-skill",
	"schemaVersion": 3,
  "name": "Open Settings",
  "tasks": [
	{
	  "action": "leftClick",
	  "target": [
		{ "controlType": "Window", "name": "Settings", "position": 1 },
		{ "controlType": "Button", "automationId": "System", "position": 1 }
	  ],
	  "offsetX": 24,
	  "offsetY": 12,
	  "delayBeforeMilliseconds": 0
	}
  ],
  "completionAssertions": [
	{
	  "name": "System page is visible",
	  "kind": "elementExists",
	  "target": [
		{ "controlType": "Window", "name": "Settings", "position": 1 },
		{ "controlType": "Text", "name": "System", "position": 1 }
	  ],
	  "timeoutMilliseconds": 5000,
	  "pollIntervalMilliseconds": 250
	}
  ]
}
```

Assertions run after playback and are combined with AND semantics. `elementExists` succeeds when the target resolves; `elementNotExists` succeeds when it does not. Each result reports success, timeout, or cancellation plus attempts, elapsed time, and the last locate result.

### Timed drags

A version-3 `drag` task can include `dragGesture`:

```json
"dragGesture": {
  "durationMilliseconds": 2300,
  "points": [
	{ "deltaX": 10, "deltaY": 80, "elapsedMilliseconds": 100 },
	{ "deltaX": 20, "deltaY": 460, "elapsedMilliseconds": 300 }
  ]
}
```

Point coordinates are relative to the press location (the located bounds plus
the task's offsets). Times are milliseconds since mouse-down; total duration ends
at mouse-up. This example holds at the last point for 2000 ms, preserving edge
auto-scrolling while selecting text. Intermediate pauses and movement paths are
also retained. The final point must match the task's `deltaX`/`deltaY`; point times
must be nonnegative, ordered, and no greater than the duration.

Playback uses `IAutomationDriver.PerformDrag` for timed gestures and releases the
button on cancellation. Custom drivers must implement this method to support
timed drags. Tasks without a gesture keep the existing fixed-duration drag path.
Previously recorded start/end-only drags cannot recover omitted hold time and
must be re-recorded. A timed drag's following delay starts after its release,
so its duration is not subtracted from that delay.

`valueEquals` and `textEquals` compare `expectedValue` with the located target's value or name/value. `screenshotChanged` compares a captured PNG with `expectedScreenshotBase64` and is intended for custom-rendered surfaces.

`textEquals` uses the element's name, falling back to its value when the name is
null; comparisons are ordinal and case-sensitive. `screenshotChanged` checks for
any difference in PNG bytes, not a visual similarity threshold.

The [Calculator sample](../Samples/Calculator/README.md) uses AI to create UI
automation for arbitrary math expressions using supported recorded controls. It
composes a version-2 skill and adds an `elementExists` assertion for the recorded
`CalculatorResults` automation ID. Studio's command-line runner executes the skill
and prints the located result text. Existence alone does not verify arithmetic;
use an appropriate text/value assertion when an expected result is known.

## Hosting constraints and safety

Create one `WinUiAutomation` instance per process/session and dispose it when the host exits. Native operations are serialized and should be called from an STA thread (a dedicated STA worker is recommended for a long-lived MCP host). The desktop must remain interactive and unlocked.

`PlaybackOptions.DryRun` resolves and records targets without sending mouse or keyboard input. Configure `AutomationScope` with allowed process IDs or window handles when using snapshots or screenshots, and provide an `IAutomationAuditSink` to `AutomationSkillRunner` to record every executed task. Skill parsing and native UI failures returned through `RunJson`/`Run` are represented by `SkillRunResult.Error` so a host can serialize a clean response.

Pass the audit sink and screenshot root through `AutomationSkillRunnerOptions`.
Dry-run playback still evaluates completion assertions against the current desktop;
it does not simulate the UI state that real input would produce. The
[JSON-RPC host](../WinUiAutomation.McpServer/README.md) accepts playback options,
while Studio's command-line runner uses the defaults and its GUI **Play** runs
tasks without completion assertions.
