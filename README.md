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

Studio shares the native output folder for x64 and x86 builds. Its clean targets leave the shared `UiAutoLib.dll` to the native project, so Visual Studio's per-project **Rebuild All** does not delete it before dependent projects copy it.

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
8. Click **C#** to generate the `RunGeneratedAutomation(IGeneratedAutomation automation, Action<int>? sleep = null)` method and copy it to the clipboard. Paste it into the template's `Program` class, replacing the sample method while retaining the adapter and interface.
9. Name the method `RunGeneratedAutomation_SearchCopilot` to match the existing `Main` call, or update `Main` to call the new method through `new WinUiAutomationAdapter(automation)`.
10. Run the generated app:

```powershell
dotnet run --project .\templates\WinUiAutomation.GeneratedApp\WinUiAutomation.GeneratedApp.csproj -c Release
```

The Search/Copilot targets depend on the Windows version and installed apps, so verify or update the recorded paths on the machine where the automation will run. Review generated code before running: it sends real mouse and keyboard input.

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
dotnet new install UiAutomation.Windows::0.1.0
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
[package README](WinUiAuto.Windows/README.md#create-an-automation-app-from-the-same-package).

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
