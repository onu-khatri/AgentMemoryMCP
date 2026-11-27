# Agent memory

Installed executable: `{{EXE_PATH}}`

## Purpose

Tiered filesystem memory with review, compaction, archive, event, outcome, promotion,
supersession, retirement, cleanup, and repository-scoped reindexing. Semantic recall
uses a local embedding model through Ollama and an isolated Qdrant collection.

## Prerequisites

- Windows x64.
- .NET 10 ASP.NET Core Runtime (x64).
- `Repository__Id`.
- Ollama with the `embeddinggemma` model for semantic recall.
- Qdrant for vector storage. Do not use a shared collection for multiple repositories.

If Ollama or Qdrant is unavailable, recall degrades to lexical behavior instead of
failing the host.

```powershell
ollama pull embeddinggemma
```

## Required settings

| Variable | Meaning |
|---|---|
| `Repository__Id` | Stable lowercase repository identifier. Required. |
| `SystemStorage__Root` | Optional absolute storage root. Default `%USERPROFILE%\.codex\AgentMemory`. |
| `Embedding__Provider` / `Embedding__TimeoutSeconds` | Local embedding behavior. |
| `Ollama__*` | Ollama endpoint/model settings. |
| `Qdrant__Host` / `GrpcPort` / `RestPort` / `Collection` | Isolated Qdrant connection. |
| `Memory__Temp__*`, `Memory__Short__*`, `Memory__Long__*`, `Memory__Limits__*` | Tier retention, review, compaction, archive, and bounds. |

## Launch

Normal use is through an MCP client. To launch manually for diagnostics:

```powershell
$env:Repository__Id = 'my-repo'
& "{{EXE_PATH}}"
```

## MCP client example (Claude Desktop shape)

For opencode, use the `mcp.servers` examples in `../MCP-CLIENT-CONFIG.md` (or the absolute path alternative).

Windows paths in JSON need doubled backslashes (`C:\\Users\\...`) or use forward slashes.

```json
{
  "mcpServers": {
    "onu-memory": {
      "command": "{{EXE_PATH_JSON}}",
      "env": {
        "Repository__Id": "my-repo"
      }
    }
  }
}
```

## Tools

`memory_status`, `memory_remember`, `memory_get`, `memory_update`, `memory_recall`,
`memory_delete`, `memory_archive`, `memory_prepare_compaction`,
`memory_commit_compaction`, `memory_compact`, `memory_record_event`,
`memory_record_outcome`, `memory_supersede`, `memory_retire`, `memory_promote`,
`memory_list_review`, `memory_mark_reviewed`, `memory_cleanup`, `memory_reindex`,
`memory_rebuild_indexes`.

## Troubleshooting

- Semantic recall looks lexical: check Ollama and the pulled `embeddinggemma` model.
- Vector errors: check Qdrant reachability and that the configured collection is
  repository-scoped.
- Start with `memory_status` to inspect the active tiers and readiness.
