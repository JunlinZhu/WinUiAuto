# UiAutomation.Windows

`UiAutomation.Windows` provides a managed API for recording a reusable node path to a Windows UI element, locating the element later, inspecting its state, and replaying mouse or keyboard input.

## Start here: I downloaded the NuGet package

These instructions use the `.nupkg` file you downloaded, without requiring a
repository checkout or a C++ build. Use a 64-bit Windows 10 or later PC with the
.NET 10 SDK installed. Studio requires an interactive, unlocked desktop; building
and running the generated app also requires the .NET 10 SDK/runtime.

The following commands work in Command Prompt (`cmd.exe`) or PowerShell. Replace
`C:\Downloads` with the folder containing your package and use the actual package
version in its filename. Start in the parent folder where you want the new app:

```bat
md MyUiAutomation
cd MyUiAutomation

REM Install the template from the downloaded package.
dotnet new install C:\Downloads\UiAutomation.Windows.0.1.0.nupkg

REM Create the app in a subfolder.
dotnet new winui-automation -n MyAutomationApp
cd MyAutomationApp

REM Restore from the downloaded package using a local cache. This avoids reusing
REM an older package with the same version from your normal NuGet cache.
dotnet restore .\MyAutomationApp.csproj --packages .\.nuget-packages --source C:\Downloads --source https://api.nuget.org/v3/index.json

REM Locate Studio or open it.
dotnet msbuild .\MyAutomationApp.csproj -t:ShowAutomationStudioPath
dotnet msbuild .\MyAutomationApp.csproj -t:OpenAutomationStudio
```

If the package is installed from NuGet.org instead of a downloaded file, use its
package ID and version:

```bat
md MyUiAutomation
cd MyUiAutomation
dotnet new install UiAutomation.Windows::0.1.0
dotnet new winui-automation -n MyAutomationApp
cd MyAutomationApp
dotnet restore .\MyAutomationApp.csproj
dotnet msbuild .\MyAutomationApp.csproj -t:OpenAutomationStudio
```

In Studio, record and verify your tasks, then click **C#**. In the generated
`Program.cs`, replace the entire placeholder `RunGeneratedAutomation` method
with the copied method. Keep the provided STA entry point, interface, and adapter;
you can add your own logic around the generated method. Build and run the app with:

```powershell
dotnet run --project .\MyAutomationApp.csproj -c Release
```

The untouched starter only prints instructions and sends no input. Generated
methods send real mouse and keyboard input, so review the code before running it.
The project is x64, uses the package's native assets, and does not require the
repository or a native C++ build.

If MSBuild reports that `ShowAutomationStudioPath` does not exist, the project
has not imported the package's targets. Restore using the downloaded package's
folder as shown above, and make sure the project references the same package
version as the file you installed. A package already cached or published under an
older version cannot be replaced in place; use the matching package/version or
publish and install a new version. Run the target with the `.csproj` path from the
project directory so MSBuild evaluates the app that restored the package.

## Requirements and hosting

Targets .NET 10 on Windows and supports x86 and x64 processes. Create and dispose one
`WinUiAutomation` instance per process/session, keep native calls on an STA thread,
and use an interactive, unlocked desktop. The snippets below belong inside an
STA entry point or worker. Build the consuming process for x86 or x64; `AnyCPU`
with `Prefer32Bit` can make native DLL selection ambiguous.

The NuGet package includes native assets under `runtimes\win-x86\native` and
`runtimes\win-x64\native`. Repository project-reference consumers must also make
the matching `UiAutoLib.dll` available at runtime. See the root [build and package
instructions](../README.md#package) and [getting started](../docs/GETTING-STARTED.md).

## Bundled Studio recorder and skill runner

The same NuGet download includes `WinUiAutomation.Studio.exe` and its dependencies
under `tools\win-x64`. This is a self-contained x64 application with the .NET 10 desktop
runtime and app-local Visual C++ runtime included; no separate .NET or Visual C++
runtime installation is needed for Studio. It requires
64-bit Windows 10 or later and an interactive, unlocked desktop. Keep all files in
the tools folder together, including its language subdirectories.

Install the library package in your project:

```powershell
dotnet add package UiAutomation.Windows --version 0.1.0
```

From the project directory, launch or locate the recorder after restore:

```powershell
dotnet msbuild -t:OpenAutomationStudio
dotnet msbuild -t:ShowAutomationStudioPath
```

These targets resolve the installed package's location even with a customized
NuGet cache. They do not launch Studio automatically during restore or build, or
copy the tool into your application's output directory. For command-line skill
playback, obtain the executable path:

```powershell
$studio = (dotnet msbuild -nologo -getProperty:WinUiAutomationStudioPath).Trim()
```

Use **Record** to capture actions and node paths, **Verify** to check targets,
**Play** to replay them, **C#** to generate code, and **Skill** to load or save
`.winui-skill.json`. To run a previously recorded or AI-generated skill without
opening the editor:

```powershell
$runner = Start-Process $studio -ArgumentList '"C:\skills\SearchCopilot.winui-skill.json"' -NoNewWindow -Wait -PassThru
$runner.ExitCode
```

Exit code `0` means playback and completion assertions succeeded; `1` means a
failure or cancellation; `2` means extra arguments in skill-runner mode. Review
recorded or AI-generated skills before execution: they send real mouse and
keyboard input, and their node paths must match the target desktop.

## Create an automation app from the same package

Install the included template with the .NET 10 SDK, then create an app:

```powershell
dotnet new install UiAutomation.Windows::0.1.0
dotnet new winui-automation -n MyAutomationApp
Set-Location .\MyAutomationApp
dotnet restore
dotnet msbuild -t:OpenAutomationStudio
```

For a locally downloaded package, replace the install command with:

```powershell
dotnet new install C:\downloads\UiAutomation.Windows.0.1.0.nupkg
```

When the package is not yet published, restore the generated project with your
local package folder as an additional source:

```powershell
dotnet restore --source C:\downloads --source https://api.nuget.org/v3/index.json
```

Record tasks in Studio and click **C#**. Replace the entire placeholder
`RunGeneratedAutomation` method in `Program.cs` with the copied method, then use
`dotnet run -c Release`. The template supplies the adapter and STA entry point;
no method renaming, repository checkout, or C++ build is required. You can add
custom logic around the generated code. The initial placeholder only prints
instructions and sends no input.

The generated app targets .NET 10 Windows x64 and references the same package
version used to install the template. The package supplies its native DLL and
x64 Visual C++ dependencies; running the app requires the .NET 10 desktop runtime.
The existing repository `WinUiAutomation.GeneratedApp` remains a separate recorded
demo rather than the harmless starter.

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
