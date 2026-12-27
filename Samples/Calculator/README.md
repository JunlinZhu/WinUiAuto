# Calculator expression sample

Uses AI to create Calculator UI automation for arbitrary math expressions using
supported recorded controls. The model plans the button sequence; the host supplies
reviewed, machine-specific node paths and runs the resulting skill through Studio.
It does not guarantee that every expression can be represented or evaluated correctly.

`Program.cs` loads unique leaf identifiers from every `*winui-skill.json` file
under `RecordedUiTasks` (including subfolders), then asks for an expression.
It sends the sorted recorded button names and automation IDs, expression, and required
task prefix to a configured OpenAI-compatible LLM API by default, or to local Ollama
when `--local` is supplied. Ollama
requests temperature 0; configured APIs use the provider's default temperature so
models that reject overrides remain compatible. The response format constrains the
result to a task plan rather than explanatory prose. The model returns an ordered plan such as:

```json
{"tasks":[{"uiTaskName":"LeftClick","nodeName":"num7Button"}]}
```

## Workflow

1. The host takes a math expression from the user, either from the `Expression:`
   console prompt or the `--expression` command-line option.
2. It sends the expression, the detailed planning prompt, the recorded Calculator
	 buttons, and the required plan prefix to the selected LLM session, requesting a
   sequence of Calculator button clicks.
3. It parses the model's plan and checks that it contains 1-512 non-null tasks. The
   returned node-name sequence is printed before composition; composition then checks
   action names and resolves controls against the recordings.
4. It composes `winui-skill.json` from the returned clicks by resolving each button
   against the previously recorded Windows Calculator node-path library under
   `RecordedUiTasks`. The recorded startup tasks and selector paths are preserved.
5. It starts `WinUiAutomation.Studio` as the runner with the composed
   `winui-skill.json`, which executes the tasks as Windows UI automation.
6. After the final click, Studio locates the Calculator result by its recorded
   `CalculatorResults` automation ID and prints the element's name or value, for
   example `Calculator result: Display is 138`.

The host first copies the recording's first two tasks unchanged (Search click and
Calculator launch), then appends the selected model's plan. When multiple recordings exist,
the first file by full path in case-insensitive alphabetical order supplies these
launch tasks; it must contain at least two tasks.
The host resolves each node to its full recorded target, reuses the recorded
offsets and timing, and saves `GeneratedSkills\<model>__<expression>_<timestamp>.winui-skill.json`
under the working directory. It then **automatically starts Studio** with that
file followed by `--fast-playback`, lets Studio write to the inherited console streams,
and returns the runner's exit code. Filename components are sanitized, and the
timestamp uses `yyyy_MM_dd_HH_mm_ss`.
No confirmation prompt or MCP server is involved.

Calculator playback uses a 100 ms stable-bounds interval instead of Studio's default
1,000 ms, reducing the wait before each button click. Both stability checks, locate
retries, the initial delay, recorded task timing, and the 200 ms post-action wait
are retained. Other Studio launches keep their defaults unless explicitly passed
`--fast-playback`. Rebuild Studio before running this updated sample. These configured
waits do not establish a measured end-to-end speedup or guarantee correctness on
every desktop; verify repeated digits and menu transitions on your machine.

## Requirements

- Windows with an interactive, unlocked desktop; .NET 10 SDK.
- Built x64 Release Studio, including its native DLL and runtime dependencies;
  follow the repository root's [build instructions](../../README.md#build).
- An OpenAI-compatible LLM API configured with `WINUIAUTO_MODEL_API_KEY`,
  `WINUIAUTO_MODEL_ENDPOINT`, and `WINUIAUTO_MODEL_NAME`, or Ollama installed/running
  on `http://localhost:11434` when using `--local`.
- A reviewed Calculator recording. The included library is machine-specific and
	English-language; the first two tasks use taskbar Search to launch Calculator,
  while the requested plan prefix opens navigation, selects Scientific mode, and
  clears the display when those controls are available. The recording must also
  include a `CalculatorResults` target. Review it before running this host: it sends real
  mouse and keyboard input. Do not interact with the desktop during playback.

## Register a local Ollama model and run

From the repository root:

```powershell
ollama pull qwen3-coder:30b
ollama create calculator-agent -f .\Samples\Calculator\Modelfile
dotnet run --project .\Samples\Calculator\Calculator.csproj -- --local --model calculator-agent
```

If Ollama is not already serving, run `ollama serve` in another terminal. Model
registration and download consume local resources; these commands are not performed
by the host. `ollama run calculator-agent` alone cannot execute desktop tools.

## Use the default OpenAI-compatible API

Set all three environment variables to use the default non-Ollama OpenAI-compatible Chat
Completions endpoint. `WINUIAUTO_MODEL_ENDPOINT` must be the complete HTTP or HTTPS
endpoint, such as `https://api.example.com/v1/chat/completions`:

```powershell
$env:WINUIAUTO_MODEL_API_KEY = "your-api-key"
$env:WINUIAUTO_MODEL_ENDPOINT = "https://api.example.com/v1/chat/completions"
$env:WINUIAUTO_MODEL_NAME = "your-model-name"
dotnet run --project .\Samples\Calculator\Calculator.csproj -- --expression "1+2"
```

Without `--local`, all three variables must be non-empty or the host reports a
configuration error. The host sends the key as a bearer token, sends the expression
and the same Calculator planning prompt as the Ollama path, requests JSON-object
output with `response_format`, and reads the plan from
`choices[0].message.content`. Use a provider/model that supports this request format.
`--local` always
selects Ollama at `http://localhost:11434/api/chat`, even when remote variables are set.

## Output and command-line options

Example output for a successful local run (paths and task details abbreviated):

```text
Expression: 12+21
Ollama returned button sequence: ...
Composed skill: ...\GeneratedSkills\calculator-agent__12+21_<timestamp>.winui-skill.json
Task 1: ...
Assertion Calculator result: Succeeded
Calculator result: Display is 33
Playback finished: ... tasks succeeded; canceled: False.
```

To provide the expression without a console prompt:

```powershell
dotnet run --project .\Samples\Calculator\Calculator.csproj -- --expression "1+2" --runner .\x64\Release\WinUiAutomation.Studio.exe
```

Options: `--local` (use Ollama; otherwise use the configured endpoint), `--expression`,
`--recorded-tasks <folder>`, `--runner <exe>`,
`--model <registered-model>` (Ollama model; default `mimo-v2.6:9b`),
`--timeout-seconds <1..3600>` (default 300), and `--help`.
The host searches `RecordedUiTasks` in the working directory, then
`Samples\Calculator\RecordedUiTasks` under the working directory, then
`RecordedUiTasks` in the application output, and finally the repository's Calculator
sample found from the application output's ancestors. Studio defaults to
`x64\Release\WinUiAutomation.Studio.exe` under the repository root.
On timeout it terminates only its owned runner; performed UI actions are not rolled
back. Host failures return 1; otherwise the Studio exit code is propagated.

## Recorded nodes and validation

`RecordedUiTasks\Calculator.winui-skill.json` contains digits 0-9, arithmetic,
parentheses, equals, clear, decimal separator, sign toggle, constants, powers,
logarithms, trigonometric controls, and the `CalculatorResults` display target.
Some controls, including `multiplyButton`, are recorded only in `mouseHover` tasks.
The host prefers a matching recorded action, but can reuse a hover path for a click.

Every request sends the complete, sorted, deduplicated leaf-node list extracted from
all `*winui-skill.json` files under `RecordedUiTasks`, including subfolders. The list
is not filtered by expression: navigation, Scientific mode, power, and all other
recorded controls remain available to the selected model. Controls absent from the recordings
cannot be supplied.

The prompt matches a button by its meaning or label, then tells the model to emit the
exact `automationId` from that button's list entry, falling back to its exact `name`
only when the ID is absent. It explicitly forbids shortening or inventing IDs (for
example, `num3Button` must not become `num3`). Unknown nodes and unsupported enum
names are rejected. When several recordings match a node, the host prefers the
requested action and then uses the first matching recording; it does not reject
duplicate node names based on selector differences. Keyboard input and wheel
tasks with a null node name require exactly one matching node-less recording;
keyboard input, wheel, and drag parameters are never invented.
The host accepts exact names/IDs, unique case-insensitive matches, and unique
apostrophe-insensitive button-label matches. For a normalized label it uses the
recorded automation ID when available. Ambiguous normalized labels remain errors.

To add controls, export versioned skills from Studio into `RecordedUiTasks`, or use
`--recorded-tasks` to select another folder. The model must omit the two launch tasks
already copied by C#, but include required mode selection, clear, and equals actions.
The prompt specifies opening navigation before Scientific selection, explicit decimal
and sign-toggle clicks, constants, balanced grouping, postfix functions, infix powers,
and a final Equals click. Available navigation, Scientific selection, and Clear controls
are supplied as a required plan prefix. For example, it asks for `56.7` before Natural
log and a grouped compound radicand before Square root. These are model instructions,
not deterministic host checks of expression semantics or button order.

The composer opens the recorded trigonometry menu before the first trigonometric
function when needed. It does not repair decimal placement, insert parentheses, check
function/literal counts, or retry rejected model responses. Empty plans, malformed
JSON, HTTP failures, and composition errors are reported without corrective retries.
Re-register `calculator-agent` after changing the Modelfile; the detailed host prompt
is sent on every request.

## Final result and completion assertion

Each composed skill includes a version-2 `elementExists` assertion named
`Calculator result`, with a 5-second timeout. Its target reuses the recorded
`CalculatorResults` path but removes the leaf's `name`, so a changed display string
does not prevent locating the result. Studio prints the element's name, falling back
to its value, and returns an error if playback/assertion fails or the text is empty.
Successful playback and a readable result do not prove arithmetic correctness;
review the plan and check the displayed result for your expression.

## Agent skill

[skills\evaluate-expression\SKILL.md](skills/evaluate-expression/SKILL.md) describes the plan/compose/run workflow.
It is guidance, not an executable JSON recording. `SkillComposer.cs` remains a
standalone deterministic composition API; `Program.cs` does not use it.
