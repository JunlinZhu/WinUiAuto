# UiAutomation.Windows

`UiAutomation.Windows` provides a managed API for recording a reusable node path to a Windows UI element, locating the element later, inspecting its state, and replaying mouse or keyboard input.

## Requirements and hosting

Targets .NET 8 on Windows and supports x86 and x64 processes. Create and dispose one
`WinUiAutomation` instance per process/session, keep native calls on an STA thread,
and use an interactive, unlocked desktop. The snippets below belong inside an
STA entry point or worker. Build the consuming process for x86 or x64; `AnyCPU`
with `Prefer32Bit` can make native DLL selection ambiguous.

The NuGet package includes native assets under `runtimes\win-x86\native` and
`runtimes\win-x64\native`. Repository project-reference consumers must also make
the matching `UiAutoLib.dll` available at runtime. See the root [build and package
instructions](../README.md#package) and [getting started](../docs/GETTING-STARTED.md).

## Capture, locate, and act

```csharp
using UiAutomation.Windows;

using var automation = new UiAutomation.Windows.WinUiAutomation();
UiCaptureResult captured = automation.CapturePath(500, 300);
UiLocateResult located = automation.Locate(captured.NodePath, new UiLocateOptions { Flash = true });

if (located.Found)
{
	// Invoke the element's default UI Automation action without simulating a mouse click.
	automation.InvokeElementAction(500, 300);
	Console.WriteLine(located.TargetState?.Name);
}
```

Use `PerformMouseAction` instead when the automation requires physical mouse input.

Capture a bounded desktop snapshot, or query only matching elements, with typed results:

```csharp
UiSnapshot snapshot = automation.GetSnapshot(options: new UiSnapshotOptions
{
	MaxDepth = 8,
	MaxElements = 250,
	Flags = UiSnapshotFlags.InteractiveOnly | UiSnapshotFlags.IncludeValues
});

UiSnapshot buttons = automation.QuerySnapshot(new UiSnapshotQuery
{
	ControlType = "Button",
	Name = "save",
	Flags = UiSnapshotQueryFlags.NameContains
});
```

Pass a window handle as `rootWindow` to limit traversal to that window. Snapshot element values are omitted unless `IncludeValues` is set, and password values are always redacted.

`MaxVisitedElements` also bounds traversal work; inspect `UiSnapshot.Truncated`
before treating a snapshot as complete. `GetScreenshot(rootWindow)` returns PNG bytes.
`AutomationScope`, supplied to the `WinUiAutomation` constructor, can restrict
explicit nonzero snapshot and screenshot roots to allowed process IDs or window
handles. A zero `rootWindow` selects the desktop and bypasses that root allow-list
check; scope is not a general sandbox for mouse or keyboard input.

For bounded playback, dry-run options, and completion assertions, use
[WinUiAutomation.Runtime](../WinUiAutomation.Runtime/README.md). The
[Calculator sample](../Samples/Calculator/README.md) uses AI to plan arbitrary math
expressions with supported recorded controls, while this library supplies the
machine-specific selectors and real desktop interaction. Review automation before
execution and check locate results and exceptions rather than assuming input succeeded.
