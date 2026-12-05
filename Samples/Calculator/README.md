# Calculator expression sample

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
	  buttons, and the required startup prefix to the selected LLM session, requesting a
   sequence of Calculator button clicks.
3. It receives and validates the model's ordered button sequence. The returned node-name
   sequence is printed before composition.
4. It composes `winui-skill.json` from the returned clicks by resolving each button
   against the previously recorded Windows Calculator node-path library under
   `RecordedUiTasks`. The recorded startup tasks and selector paths are preserved.
5. It starts `WinUiAutomation.Studio` as the runner with the composed
   `winui-skill.json`, which executes the tasks as Windows UI automation.
6. After the final click, Studio locates the Calculator result by its recorded
   `CalculatorResults` automation ID and prints the element's name or value, for
   example `Calculator result: Display is 138`.

The host first copies the recording's first two tasks unchanged (Search click and
Calculator launch), then appends Ollama's plan. When multiple recordings exist,
the first file by full path in case-insensitive alphabetical order supplies these
launch tasks; it must contain at least two tasks.
The host resolves each node to its full recorded target, reuses the recorded
offsets and timing, and saves `GeneratedSkills\<unique-id>.winui-skill.json`
under the working directory. It then **automatically starts Studio** with that
file as its single argument, streams output, and returns the runner's exit code.
No confirmation prompt or MCP server is involved.

## Requirements

- Windows with an interactive, unlocked desktop; .NET 8 SDK.
- Built x64 Release Studio, including its native DLL and runtime dependencies.
- An OpenAI-compatible LLM API configured with `WINUIAUTO_MODEL_API_KEY`,
  `WINUIAUTO_MODEL_ENDPOINT`, and `WINUIAUTO_MODEL_NAME`, or Ollama installed/running
  on `http://localhost:11434` when using `--local`.
- A reviewed Calculator recording. The included library is machine-specific and
  English-language; startup tasks use taskbar Search to launch Calculator and select
	Scientific mode. Review the recordings before running this host: it sends real
  mouse and keyboard input. Do not interact with the desktop during playback.

## Register the model and run

From the repository root:

```powershell
ollama pull qwen3-coder:30b
ollama create calculator-agent -f .\Samples\Calculator\Modelfile
dotnet run --project .\Samples\Calculator\Calculator.csproj -- --local --model calculator-agent
```

If Ollama is not already serving, run `ollama serve` in another terminal. Model
registration and download consume local resources; these commands are not performed
by the host. `ollama run calculator-agent` alone cannot execute desktop tools.

### Use another LLM API

Set all three environment variables to use the default non-Ollama OpenAI-compatible Chat
Completions endpoint. `WINUIAUTO_MODEL_ENDPOINT` must be the complete HTTP or HTTPS
endpoint, such as `https://api.example.com/v1/chat/completions`:

```powershell
$env:WINUIAUTO_MODEL_API_KEY = "your-api-key"
$env:WINUIAUTO_MODEL_ENDPOINT = "https://api.example.com/v1/chat/completions"
$env:WINUIAUTO_MODEL_NAME = "your-model-name"
dotnet run --project .\Samples\Calculator\Calculator.csproj -- --expression "1+2"
```

Without `--local`, all three variables are required. The host sends the key as a bearer token, sends the expression and the same Calculator
planning prompt as the Ollama path, and reads the plan from the standard
`choices[0].message.content` response. If any of the three variables is set, all three
must be non-empty; otherwise the host reports a configuration error. `--local` always
selects Ollama at `http://localhost:11434/api/chat`, even when remote variables are set.

Example run:

```text
Expression: 12+21
Composed skill: ...\GeneratedSkills\<unique-id>.winui-skill.json
Task 1: ...
Studio exit code: 0
```

To provide the expression without a console prompt:

```powershell
dotnet run --project .\Samples\Calculator\Calculator.csproj -- --expression "1+2" --runner .\x64\Release\WinUiAutomation.Studio.exe
```

Options: `--local` (use Ollama; otherwise use the configured endpoint), `--expression`,
`--recorded-tasks <folder>`, `--runner <exe>`,
`--model <registered-model>` (Ollama model; default `mimo-v2.6:9b`),
`--timeout-seconds <1..3600>` (default 300), and `--help`.
The host searches the working directory, application output, and Calculator sample
for `RecordedUiTasks`, preferring the working directory. Studio defaults to
`x64\Release\WinUiAutomation.Studio.exe` under the repository root.
On timeout it terminates only its owned runner; performed UI actions are not rolled
back. Host failures return 1; otherwise the Studio exit code is propagated.

## Recorded nodes and validation

`RecordedUiTasks\Calculator.winui-skill.json` contains the digit, arithmetic,
parenthesis, equals, clear, and `decimalSeparatorButton` controls.
Some controls, including `multiplyButton`, are recorded only in `mouseHover` tasks.
The host prefers a matching recorded action, but can reuse a hover path for a click.

Every request sends the complete, sorted, deduplicated leaf-node list extracted from
all `*winui-skill.json` files under `RecordedUiTasks`, including subfolders. The list
is not filtered by expression: navigation, Scientific mode, power, and all other
recorded controls remain available to Ollama. Controls absent from the recordings
cannot be supplied.

The prompt matches a button by its meaning or label, then tells Ollama to emit the
exact `automationId` from that button's list entry, falling back to its exact `name`
only when the ID is absent. It explicitly forbids shortening or inventing IDs (for
example, `num3Button` must not become `num3`). Unknown or ambiguous nodes and
unsupported enum names are rejected. Repeated recordings of the same selector path
are allowed even when coordinates differ. Keyboard input and wheel
tasks with a null node name require exactly one matching node-less recording;
keyboard input, wheel, and drag parameters are never invented.
If Ollama omits apostrophes from a returned button label, the host resolves the
label only when that punctuation-insensitive match is unique, then uses its recorded
automation ID. Ambiguous labels remain errors rather than being guessed.

To add controls, export versioned skills from Studio into `RecordedUiTasks`, or use
`--recorded-tasks` to select another folder. The model must omit the two launch tasks
already copied by C#, but include required mode selection, clear, and equals actions.
The prompt specifies opening navigation before Scientific selection, explicit decimal
buttons, pi, balanced grouping, and unary-function ordering. A button-name mapping connects
the semantic identifiers in the examples to the supplied recorded labels. Compound function
arguments require grouping; simple arguments such as `ln(56.7)` do not. The host checks
required function presence and literal-button counts, and rejects unmatched or out-of-order
parentheses before playback. Available navigation,
Scientific selection, and Clear controls are also supplied as an explicit required
plan prefix, rather than left to the model's assumptions about the initial UI state.
For example, enter
`56.7` before pressing Natural log; evaluate a complete compound radicand before
pressing Square root. It includes button-order examples and a final completeness
check. If required controls are missing, the model is instructed to return an empty
plan, which the host rejects before playback. Re-register `calculator-agent` after
changing the Modelfile; the detailed host prompt is sent on every request.
Missing decimal separators are repaired only when the digit sequence matches exactly.
For a nonempty plan that fails validation, the host sends the rejected response and the
validation error back to Ollama for up to three total attempts. It never guesses where to
insert parentheses. If correction fails, it reports the error without saving or running
the plan. Empty plans, malformed JSON, and HTTP failures are not retried.
It validates the task sequence and skill structure, not expression semantics or the
displayed result. Successful playback is not proof of arithmetic correctness.

## Agent skill

`skills\evaluate-expression\SKILL.md` describes the same plan/compose/run workflow.
It is guidance, not an executable JSON recording. `SkillComposer.cs` remains a
standalone deterministic composition API; `Program.cs` does not use it.
