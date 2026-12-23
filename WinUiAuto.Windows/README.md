# UiAutomation.Windows

Record Windows UI interactions with the bundled **WinUiAutomation Studio**, then
replay them, save them as a skill, or generate a C# automation method.

## Quick start: record your first automation

Studio requires **64-bit Windows 10 or later** and an interactive, unlocked
desktop. It is self-contained; you do not need to install .NET or Visual C++
runtimes just to record.

0. **Download or install [UiAutomation.Windows](https://www.nuget.org/packages/UiAutomation.Windows).**
   Download the `.nupkg`, or install it in an existing project with
	  `dotnet add package UiAutomation.Windows`.
1. **Locate and run `WinUiAutomation.Studio.exe`.** For a downloaded package,
   rename a copy of the `.nupkg` to `.zip`, extract it, and open the executable in
   `tools\win-x64`. Keep all files and language subfolders together. For an
   installed package, run `dotnet msbuild -t:OpenAutomationStudio` from the project
   directory; `dotnet msbuild -t:ShowAutomationStudioPath` shows its location.
2. Click **Record** to start recording.
3. Move the mouse cursor over the target element and wait for its bounding
   rectangle to turn green.
4. Left-click, right-click, or double-click the element, drag with the left button,
   or enter keyboard input.
5. Repeat steps 3-4 for the remaining actions.
6. Click **Stop Recording** to finish.
7. Choose what to do with the recorded UI tasks:
   - **Play**: replay the tasks.
   - **Skill**: save the tasks as a `.winui-skill.json` file. To load a saved skill,
	 use **Clear**, then **Skill** when the Node Path field is empty.
	  - **C#**: save a complete C# project in a new or empty folder and open its
	 `.csproj` in the Windows-associated IDE. The generated method is also copied
	 to the clipboard. Opening the project does not run the automation.

The **C#** and **WinApp** export and **Skill** save/load dialogs start in
`C:\Users\Default\Documents`. You can browse to another folder before saving or loading.

Before clicking **C#**, optionally check **Name**, **Class**, or **AutoID** under
**Fields to match exactly** to require exact matches for those fields. **Class**
and **AutoID** are checked by default; **Name** is unchecked (`omit=1`), allowing
native lookup to relax the name only after a strict match fails. Playback, skill
export, and generated C# preserve the recorded values and send an `omit` bitmask
on each path node (`1` = Name,
`2` = ClassName, `4` = AutomationId). Native lookup retries the complete path,
cumulatively ignoring unchecked fields in that order; checked fields remain
required. Paths without `omit` retain their existing matching behavior. The
original recording is unchanged. Existing `omit` metadata in loaded skills is
preserved. These options apply to **Play**, **C#**, and **Skill**. **WinApp** script
export always retains recorded selector fields because winapp does not support
the native locator's strict-then-relaxed retries. Ambiguous targets still fail
rather than sending input to an arbitrary element. Structural ancestors (such as
offscreen popup wrappers) can scope a WinApp search, but resolved action targets
must remain visible.

**Playback and generated code send real mouse and keyboard input.** Review the
tasks before running them, and do not interact with the desktop during playback.

Keyboard recording follows the foreground application, regardless of the mouse
pointer's position. Keyboard tasks appear without requiring mouse movement, and
stopping recording saves any remaining keyboard input.

Drags retain movement timestamps and the full mouse-down-to-mouse-up duration.
Holding the pointer at a browser's bottom edge while selecting text is therefore
replayed with the button still pressed, allowing edge auto-scrolling. Skill JSON
(schema version 3) and generated C# preserve this timeline. Old recordings retain
legacy drag behavior; re-record them to capture missing hold time. WinApp script
export rejects timed drags rather than silently dropping their timing; use **Play**,
**Skill**, or **C#** instead.

## Create an automation app from the recorded C# method

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).
Studio's **C#** export creates `Program.cs` with the recorded method, STA entry
point, interface, and adapter, plus an x64 Windows project referencing the same
`UiAutomation.Windows` version as Studio. Restore the package and review the code
before running. For an unpublished/local package, use its folder as a restore
source as shown below. Existing project or `Program.cs` files are not overwritten.

Alternatively, use the supplied starter template and paste the copied method:
The package includes an x64 app template; no repository checkout or C++ build is
required. Commands below use PowerShell. Replace `C:\Downloads` and `0.1.5` with
your package folder and version.

1. Install the template from the same package used for recording:

   ```powershell
   dotnet new install C:\Downloads\UiAutomation.Windows.0.1.5.nupkg
   ```

	  For NuGet.org instead, use `dotnet new install UiAutomation.Windows` to install
   the latest published version.

2. Create the app in a new subfolder:

   ```powershell
   dotnet new winui-automation -n MyAutomationApp
   Set-Location .\MyAutomationApp
   ```

3. Restore using your downloaded package folder and a project-local cache:

   ```powershell
   dotnet restore .\MyAutomationApp.csproj --packages .\.nuget-packages --source C:\Downloads --source https://api.nuget.org/v3/index.json
   ```

   If using the published NuGet.org package, `dotnet restore` is sufficient.

4. In Studio, click **C#** and export to a separate folder if needed to copy the
   method. In the template app's `Program.cs`, replace
   the **entire** placeholder `RunGeneratedAutomation` method with the copied
   method. Keep the supplied STA entry point, `IGeneratedAutomation` interface,
   and adapter. You can add custom logic around the generated method.

5. Prepare the target desktop as it was at the start of the recording, review
   the code, then build and run:

   ```powershell
   dotnet run --project .\MyAutomationApp.csproj -c Release
   ```

The untouched starter only prints instructions and sends no input. The generated
app targets .NET 10 Windows x64; the package supplies its native DLL and x64
Visual C++ dependencies. Running the app requires the .NET 10 desktop runtime
(included with the SDK).

## Video demos

[AI Calculator demo](https://github.com/JunlinZhu/WinUiAuto/discussions/16)

For users interested in AI-created automation: an AI model converts a math
expression into Calculator button clicks, and Studio executes them using
recorded node paths. See the [Calculator source code](https://github.com/JunlinZhu/WinUiAuto/tree/master/Samples/Calculator)
and [sample setup instructions](../Samples/Calculator/README.md).

[Record and replay an Edge, YouTube, and Copilot workflow](https://github.com/JunlinZhu/WinUiAuto/discussions/28)

Use Studio to record a YouTube search in Microsoft Edge, copy selected comments,
and paste them into Copilot. Generate a standalone C# automation application
and run it to replay the workflow.

## Advanced reference

<details>
<summary>Hosting, command-line skill playback, troubleshooting, and API examples</summary>

### Requirements and hosting

The managed API targets .NET 10 on Windows and supports x86 and x64 processes.
Create and dispose one `WinUiAutomation` instance per process/session, keep native
calls on an STA thread, and use an interactive, unlocked desktop. Build for x86
or x64; `AnyCPU` with `Prefer32Bit` can make native DLL selection ambiguous.

The NuGet package includes native assets under `runtimes\win-x86\native` and
`runtimes\win-x64\native`. Repository project-reference consumers must also make
the matching `UiAutoLib.dll` available at runtime. See the root [build and package
instructions](../README.md#package) and [getting started](../docs/GETTING-STARTED.md).

### Command-line skill playback

The Studio MSBuild targets resolve the installed package's location even with a
customized NuGet cache. They do not launch Studio during restore or build, or copy
it into your application's output directory. From the restored project directory,
run a reviewed skill without opening the editor:

```powershell
$studio = (dotnet msbuild -nologo -getProperty:WinUiAutomationStudioPath).Trim()
$runner = Start-Process $studio -ArgumentList '"C:\skills\SearchCopilot.winui-skill.json"' -NoNewWindow -Wait -PassThru
$runner.ExitCode
```

Exit code `0` means playback and completion assertions succeeded; `1` means a
failure or cancellation; `2` means extra arguments in skill-runner mode. Recorded
or AI-generated skills send real input, and their paths must match the desktop.
For bounded playback, dry-run options, and completion assertions, see
[WinUiAutomation.Runtime](../WinUiAutomation.Runtime/README.md).

### Troubleshooting package setup

If MSBuild reports that `ShowAutomationStudioPath` does not exist, the project has
not imported the package's targets. Restore using the downloaded package folder
as shown above, and check that the project references the same package version.
An older cached or published package cannot be replaced in place; use a matching
package/version or publish and install a new version. Run the target from the
project directory with the `.csproj` path so MSBuild evaluates the correct app.

### Capture, locate, and act

These snippets belong inside an STA entry point or worker.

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

Review automation before execution and check locate results and exceptions
rather than assuming input succeeded.

</details>
