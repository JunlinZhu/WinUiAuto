---
name: evaluate-expression
description: Use the local calculator-agent Ollama model to turn a math expression into an ordered Windows Calculator button-click JSON plan.
---

# Get a Calculator button-click plan from Ollama

This workflow is for entering a math expression in Ollama chat and receiving a text
plan of Calculator button IDs. It does not click buttons or operate the desktop.

## Set up the Ollama model

Run these commands from `Samples\Calculator` in PowerShell:

```powershell
ollama pull qwen3-coder:30b
ollama create calculator-agent -f .\Modelfile
ollama run calculator-agent
```

In an Ollama chat UI, select the registered `calculator-agent` model instead of the
base `qwen3-coder:30b` model. Then enter an expression, for example `12+3.4`.

Expected response shape:

```json
{"tasks":[
  {"uiTaskName":"LeftClick","nodeName":"clearButton"},
  {"uiTaskName":"LeftClick","nodeName":"num1Button"},
  {"uiTaskName":"LeftClick","nodeName":"num2Button"},
  {"uiTaskName":"LeftClick","nodeName":"plusButton"},
  {"uiTaskName":"LeftClick","nodeName":"num3Button"},
  {"uiTaskName":"LeftClick","nodeName":"decimalSeparatorButton"},
  {"uiTaskName":"LeftClick","nodeName":"num4Button"},
  {"uiTaskName":"LeftClick","nodeName":"equalButton"}
]}
```

The plan begins with `clearButton` and ends with `equalButton`. Calculator should
already be open in Scientific mode before manually applying the plan. The IDs are
names in the model's prompt, not instructions that Ollama can execute.

## Limits and discovery

Ollama loads the instructions in `Modelfile`; Ollama chat does not discover or load
this `SKILL.md`. This file is guidance only for an external agent runtime that supports
Agent Skills. The current `Samples\Calculator\skills\evaluate-expression` location
is not an Ollama discovery path and is not automatically registered with every agent.
For GitHub Copilot repository skills, place the skill at
`.github\skills\evaluate-expression\SKILL.md` in the repository root; other runtimes
may require a different skills directory.

To make the plan actually click Calculator buttons, a separate agent/tool integration
must execute the returned IDs. Do not claim the expression was evaluated or the result
verified merely because Ollama returned a plan.
