# UiAutomation.Windows

Record yourself clicking and typing around Windows apps, browser pages, and third-party software, then replay that exact workflow on demand — or turn it into a standalone C# app. One recording can move across multiple windows and browsers (Edge, Chrome, Firefox) in a single pass.

Everything ships in the box: a visual recorder (**WinUiAutomation Studio**)
for capturing and replaying workflows, and a .NET library for driving the
same automation from your own code.

Recording, native playback, and generated C# apps use Windows UI Automation
directly, with no dependencies on WinAppDriver, WebDriver, Selenium, or Appium.
The optional WinApp PowerShell export requires a separate `winapp` installation.

Each UI element is recorded with its own independent node path, an AI model can use a library of recorded node paths to help compose new workflows on the fly (see the Calculator example below).

> **Heads up:** recordings and generated code send real mouse and keyboard
> input to your desktop. Always review a workflow before running it, and
> don't use your computer while it's playing back.

## Quick start: record your first automation

**Requirements:** 64-bit Windows 10+, with an interactive desktop (unlocked,
not over a locked RDP session). Studio is self-contained — no .NET or Visual
C++ runtime install needed just to record and replay.

1. **Get Studio.** Download the package from
   [NuGet.org](https://www.nuget.org/packages/UiAutomation.Windows), or add
   it to a project with:
   ```powershell
   dotnet add package UiAutomation.Windows
   ```
2. **Open it.**
   - Downloaded the `.nupkg` directly? Rename your copy to `.zip`, extract
     it, and run `WinUiAutomation.Studio.exe` from `tools\win-x64`. Keep all
     the files and language folders together.
   - Added it to a project? Run `dotnet msbuild -t:OpenAutomationStudio`
     from the project folder (or `dotnet msbuild -t:ShowAutomationStudioPath`
     to just see where it lives).
3. Click **Record**.
4. Hover over the element you want to interact with and wait for its
   outline to turn green, then click, right-click, double-click, drag, or
   type — whatever the workflow needs. Repeat for each step.
5. Click **Stop Recording**. The last element's highlight clears immediately.
6. Decide what to do with it:
   - **Play** — run it right away.
   - **Skill** — save it as a `.winui-skill.json` file you can reload later
     (open an empty recording and click **Skill** to load one back in).
   - **C#** — export a ready-to-run C# project, and copy the generated
     method to your clipboard. This just creates the project; it doesn't
     run anything.

Matching options worth knowing about: before exporting, you can check
**Name**, **Class**, or **AutoID** under **Fields to match exactly**. By
default, **Class** and **AutoID** must match exactly, while **Name** is
allowed to relax if a strict match fails — this makes playback more
resilient to small UI changes. These settings apply to **Play**, **C#**,
and **Skill** exports; **WinApp** script export always matches on the exact
recorded fields instead.

## Turn a recording into a standalone C# app

**Requirements:** [.NET 10 SDK](https://dotnet.microsoft.com/download/dotnet/10.0).

1. Record or load your UI tasks in Studio, then stop recording.
2. Click **C#** and save `WinUiAutomation.GeneratedApp.csproj`. Confirm any
   replacements. Studio writes the project and a complete `Program.cs`,
   then opens the project in your associated IDE, normally Visual Studio.
   You do not need to install a template or paste the generated method.
3. Review the generated code and make any changes your workflow needs.
4. From the saved project folder, restore packages:
   ```powershell
   dotnet restore .\WinUiAutomation.GeneratedApp.csproj
   ```
   If you used a downloaded or unpublished package, specify its folder:
   ```powershell
   dotnet restore .\WinUiAutomation.GeneratedApp.csproj --packages .\.nuget-packages --source C:\Downloads --source https://api.nuget.org/v3/index.json
   ```
   Replace `C:\Downloads` with your package folder. The generated project
   references the package version used by Studio.
5. Return your desktop and applications to their recording starting state,
   then build and run:
   ```powershell
   dotnet run --project .\WinUiAutomation.GeneratedApp.csproj -c Release
   ```

Exporting or opening the project does not execute it. Running the generated
app sends real mouse and keyboard input; avoid using the desktop during replay.

The `dotnet new winui-automation` template remains an optional alternative
for creating an app manually. Its untouched starter only prints instructions;
Studio-exported projects already contain your recorded automation.

## See it in action

- [AI Calculator demo](https://github.com/JunlinZhu/WinUiAuto/discussions/16) —
  an AI model turns a math expression into Calculator button clicks, which
  Studio then plays back from the recorded element paths. See the
  [source](https://github.com/JunlinZhu/WinUiAuto/tree/master/Samples/Calculator)
  and [setup notes](../Samples/Calculator/README.md).
- [Edge + YouTube + Copilot demo](https://github.com/JunlinZhu/WinUiAuto/discussions/28) —
  record a YouTube search, copy comments, and paste them into Copilot, then
  replay the whole thing as a generated C# app.

## Going further

<details>
<summary>Hosting the library yourself, running skills from the command
line, and troubleshooting</summary>

### Using the library directly

Targets .NET 10 on Windows, x86 and x64. Create one `WinUiAutomation`
instance per process, keep native calls on an STA thread, and run against
an interactive, unlocked desktop. Build for x86 or x64 specifically —
`AnyCPU` with `Prefer32Bit` can make native DLL selection ambiguous.

```csharp
using UiAutomation.Windows;

using var automation = new UiAutomation.Windows.WinUiAutomation();
UiCaptureResult captured = automation.CapturePath(500, 300);
UiLocateResult located = automation.Locate(captured.NodePath, new UiLocateOptions { Flash = true });

if (located.Found)
{
    automation.InvokeElementAction(500, 300); // triggers the element's default action, no simulated click
    Console.WriteLine(located.TargetState?.Name);
}
```

Use `PerformMouseAction` instead of `InvokeElementAction` when you need an
actual simulated mouse click.

You can also take a snapshot of the desktop (or a specific window) and query
it for matching elements:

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

A few details worth knowing:
- Pass `rootWindow` to limit the search to one window; `0` searches the
  whole desktop.
- Element values are left out unless you set `IncludeValues`; password
  fields are always redacted regardless.
- `MaxVisitedElements` caps how much work a snapshot does — check
  `UiSnapshot.Truncated` before assuming you got everything.
- `GetScreenshot(rootWindow)` returns PNG bytes.
- `AutomationScope` (passed to the `WinUiAutomation` constructor) can
  restrict snapshots/screenshots to specific process IDs or window handles
  when you pass an explicit nonzero root — it's a filter for *those* calls,
  not a general sandbox for mouse/keyboard input.

Always check locate results and catch exceptions rather than assuming input
succeeded.

### Running a saved skill from the command line

From your restored project folder:

```powershell
$studio = (dotnet msbuild -nologo -getProperty:WinUiAutomationStudioPath).Trim()
$runner = Start-Process $studio -ArgumentList '"C:\skills\SearchCopilot.winui-skill.json"' -NoNewWindow -Wait -PassThru
$runner.ExitCode
```

Exit codes: `0` = playback and completion checks passed, `1` = failure or
cancellation, `2` = unexpected extra arguments. As always, review a skill
before running it — it will send real input, and it needs to match what's
actually on screen.

For bounded playback, dry runs, and completion assertions, see
[WinUiAutomation.Runtime](../WinUiAutomation.Runtime/README.md).

### Troubleshooting

**"`ShowAutomationStudioPath` does not exist" when running an MSBuild
target** — your project hasn't picked up the package's build targets yet.
Restore from the downloaded package folder (see Quick start, step 1) and
make sure the project references the same package version. Run the target
from the project directory, pointing at the `.csproj`, so MSBuild evaluates
the right project.

**Can't replace a cached/published package in place** — install a new
version instead, or point to a matching package/version explicitly.

### Good to know about recordings

- **Keyboard input** is captured based on whichever app has focus, not
  where your mouse is — so you can type without moving the cursor, and
  anything still buffered is saved when you stop recording.
- **Drags** keep their original timing, including how long the button stayed
  down. That means something like holding the pointer at a browser's edge
  while selecting text (to trigger auto-scroll) will replay correctly. This
  needs the current skill format (schema version 3); older recordings won't
  have this timing and should be re-recorded. WinApp script export approximates
  timed drags with a single endpoint drag, preserving the first-sample delay
  and using the full recorded duration as the destination dwell. Each timed drag warns that intermediate movement,
  pauses, and movement duration aren't preserved — use Play, Skill, or C# export
  when those matter (for example, edge-held auto-scroll).
- **Matching fields (`omit`)**: when exported, each path node can carry a
  bitmask of which fields are allowed to relax if an exact match fails
  (`1` = Name, `2` = ClassName, `4` = AutomationId). Fields you checked in
  Studio stay required; others are retried with progressively looser
  matching in that order. If only the leaf is missing and its recorded bounds
  match its parent's nonempty bounds exactly, native lookup returns the live
  parent regardless of `omit`. Existing `omit` data in a loaded skill is kept
  as-is. WinApp export ignores this and always matches exactly, since it
  can't do the retry logic. Either way, Studio won't guess — an ambiguous
  match still fails instead of acting on the wrong element.

### More resources

- [Build and packaging instructions](../README.md#package)
- [Getting started guide](../docs/GETTING-STARTED.md)

</details>