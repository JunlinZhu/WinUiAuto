# WinUiAutomation.McpServer

This console host exposes the runtime over newline-delimited JSON-RPC on stdin/stdout.
It provides `tools/list`, `get_snapshot`, `query_snapshot`, `run_skill`, `locate`,
`perform_action`, and `get_screenshot`. Snapshot, locate, and skill results use the
existing `UiSnapshot`, `UiLocateResult`, and `SkillRunResult` shapes; the skill result
contains its `PlaybackResult` and completion assertion results.

## Build and run

Requires Windows, .NET 10, the native DLL matching the host architecture, and an
interactive, unlocked desktop. Build the native x64 library with the root
[build instructions](../README.md#build), then run from the repository root:

```powershell
dotnet run --project .\WinUiAutomation.McpServer\WinUiAutomation.McpServer.csproj -c Release
```

This project is not included in `WinUiAuto.sln`; the command builds it separately.
Its project copies an existing native DLL into the host output but does not build
the native library. Create one host process per automation session.

## Request format and tools

Send one JSON object per line. Tool names are called directly as JSON-RPC methods;
the current host does not implement MCP `initialize` or `tools/call` dispatch, so a
standard MCP client may require an adapter rather than working unchanged.

```json
{"jsonrpc":"2.0","id":1,"method":"get_snapshot","params":{"options":{"maxDepth":8,"maxElements":250}}}
```

| Method | Parameters | Result |
| --- | --- | --- |
| `tools/list` | None | Tool names, descriptions, and basic input schemas |
| `get_snapshot` | Optional `rootWindow`, `options` | Bounded desktop/window snapshot |
| `query_snapshot` | Required `query`; optional `rootWindow`, `options` | Matching snapshot elements |
| `locate` | Required `nodePath` JSON array; optional `options` | Located bounds and element state |
| `perform_action` | Required `action`, `bounds`; optional `offsetX`, `offsetY`, `deltaX`, `deltaY` | `{ "succeeded": true }` after a mouse action |
| `run_skill` | Required `skill` JSON object or JSON string; optional `playbackOptions` | Playback and completion assertion results |
| `get_screenshot` | Optional `rootWindow` | `{ "pngBase64": "..." }` |

Pass a numeric window handle as `rootWindow`. Action names are camel-case enum
strings such as `leftClick`. `run_skill` accepts the file's contents, not a path;
the client must read a saved `.winui-skill.json` file before submitting it. Set
`playbackOptions.dryRun` to `true` to resolve targets without sending input.
Completion assertions still inspect the current desktop in dry-run mode.

Check both JSON-RPC `error` responses and `result.succeeded`/`result.error` from
`run_skill`; receiving a JSON-RPC result does not mean every task/assertion succeeded.

## AI workflows and safety

An AI client supplies the model and orchestration; this host executes UI operations.
The [Calculator sample](../Samples/Calculator/README.md) instead uses an LLM to create
automation for arbitrary math expressions using supported recorded controls and
runs the resulting skill directly through Studio, without this server.

Native automation is initialized on startup and disposed when stdin closes. When
embedding the host, keep native calls on an STA-compatible thread. Review skill JSON
before execution and configure `AutomationScope` or auditing in host code when needed;
the current command-line host does not expose scope/audit configuration as tool parameters.
Do not mix diagnostic logs into stdout, which is reserved for JSON-RPC responses.
