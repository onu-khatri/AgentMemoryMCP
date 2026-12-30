# Connecting a consumer to the AgentMcpHelper MCP servers (stdio)

This document tells a **consumer application** how to run an AgentMcpHelper MCP server
locally and provide its settings.

AgentMcpHelper is a set of **dedicated stdio hosts**, one per module. A consumer launches
only the host(s) whose tools it needs. There is no Docker, no remote registry, and no
composite host: the tools live inside their own host.

---

## Hosts

| Host | Project | Exposes |
|---|---|---|
| Session | `src/Hosts/AgentSession.MCP.SessionHost` | the 6 `session` tools |
| Memory | `src/Hosts/AgentSession.MCP.MemoryHost` | the 20 `memory_*` tools |
| ASP.NET intelligence | `src/Hosts/AgentSession.MCP.AspNetIntelligenceHost` | the 35 api-db tools |
| Database query | `src/Hosts/AgentSession.MCP.DatabaseQueryHost` | the 10 database-query tools (live SQL, migrations history, DAB raw SQL/GraphQL/REST reads) |

All three share `src/Hosts/AgentSession.MCP.Hosting` (`StdioHostLauncher`, hosting options,
rate limiting, readiness) and the `AgentSession.MCP.Protocol` adapter (pipeline, filters, catalog).

---

## Architecture

```text
Consumer app (e.g. MIDALoans)
   └── launches the specific host project with its own environment

AspNetIntelligenceHost (one local process)
   ├── source scanning: reads the consumer's own files directly via TargetApp__SolutionRoot
   └── live tools: Swagger / API execution / SQL / token — over the network
```

The source-scanning tools read the consumer's repository directly through
`TargetApp__SolutionRoot` on the local filesystem. No bind-mount, no shared multi-tenant
mount, no in-container path indirection — the host runs on the same machine as the code.

---

## Consumer settings

Settings shared by every host:

| Env var | Meaning |
|---|---|
| `Repository__Id` | Stable lowercase repository identifier (letters/digits/hyphens); storage is keyed to it. **Required.** |
| `SystemStorage__Root` | Absolute local storage root; defaults to `%USERPROFILE%/.codex/AgentMemory`. |
| `Host__ShutdownTimeoutSeconds` | Graceful shutdown bound (1–300). |
| `Host__RateLimitPermitLimit` / `RateLimitQueueLimit` / `RateLimitWindowSeconds` | Per-capability rate limiting. |
| `OnuObservability__*` | Telemetry; remote export off by default. |

### Session host (`AgentSession.MCP.SessionHost`)

| Env var | Meaning |
|---|---|
| `SessionCoordination__ClaimLeaseMinutes` | Server-time task lease (default 15). |
| `SessionCoordination__SnapshotLifetimeMinutes` | Resume snapshot validity (default 60). |
| `Memory__Limits__*` | `MaxContentBytes`, `MaxRecordBytes`, `MaxJsonDepth`, `MaxMutationBatch`, `MaxRecallResults`. |

### Memory host (`AgentSession.MCP.MemoryHost`)

| Env var | Meaning |
|---|---|
| `Memory__Temp__MaxAgeHours` / `CleanupIntervalMinutes` / `MaxEntriesPerSession` | Temp-tier retention and cleanup. |
| `Memory__Short__ReviewAfterDays` / `CompactionCandidateAfterDays` / `ArchiveAfterDays` / `MaxActiveRecords` / `ArchiveCompression` | Short-tier review/compaction/archive policy. |
| `Memory__Long__RequiredIndependentConfirmations` / `MinimumSimilarity` / `DefaultMaxResults` / `AllowAuthoritativeVerification` | Long-tier candidate validation + recall. |
| `Memory__Limits__*` | Content/record/json/batch/result and archive byte bounds. |
| `Embedding__Provider` / `TimeoutSeconds` / `MaxBatchSize` / `MaxInputBytes` / `Ollama__*` | Local embedding (`ollama`, `embeddinggemma`). |
| `Qdrant__Host` / `GrpcPort` / `RestPort` / `Collection` | Isolated Qdrant collection for long-term recall. |

### ASP.NET intelligence host (`AgentSession.MCP.AspNetIntelligenceHost`)

| Env var | Meaning |
|---|---|
| `TargetApp__SolutionRoot` | Absolute path to the consumer's repository on the local machine (e.g. `C:\Git\MIDALoans`). |
| `TargetApp__AppConfigPath` | Relative path to the app config file (optional). |
| `TargetApp__ControllersPath` | Relative path to generated controllers. |
| `TargetApp__MigrationsPath` | Relative path to EF migrations + `LibDbContextModelSnapshot`. |
| `TargetApp__SwaggerBaseUrl` | Swagger/OpenAPI base URL. |
| `TargetApp__ExecutionBaseUrl` | Target API base URL for execution. |
| `TargetApp__SwaggerGroups` | Comma/semicolon-separated Swagger group names. |
| `Sql__ServerOverride` | Optional server override applied to the resolved connection. |
| `Sql__ConnectionString` | Optional per-consumer connection string (falls back to `MSSQL_CONNECTION_STRING`). |
| `Sql__QueryTableBlocklist` | Comma/semicolon-separated tables denied for data queries. |
| `Sql__DataQueryMaxRows` | Row cap for `query_table_records`. |
| `Sql__TestDatabaseConfirmed` | `true` after the resolved catalog is confirmed as a test database (unlocks writes + data queries). |
| `MSSQL_CONNECTION_STRING` | SQL connection string (Windows Integrated Security). |
| `McpServer__*` | `PageSizeDefault`/`PageSizeMax`/`MaxDepth`/`ResponseMaxBytes` (negative values behave as 0)/`ResponseOutputDirectory` (directory for `data`/`multipart`/`files`/`stream` response files) and discovery TTLs. |
| `RequestAuth__*` | Default + mandatory headers/cookies; `RequestAuth__TokenProvider__*` token retrieval (`Url`, `Method`, `RequestBodyJson`, `TokenJsonPath`, `HeaderName`, `UseAuthorizationHeader`, `CacheSeconds`). |
| `Docker__ComposeProjectPath` | Directory of the app's `docker-compose.yml` for `docker_ps`/`docker_logs` — an absolute path, or a name/relative path resolved under `TargetApp__SolutionRoot`. |

### Database query host (`AgentSession.MCP.DatabaseQueryHost`)

| Env var | Meaning |
|---|---|
| `MSSQL_CONNECTION_STRING` | SQL connection string (Windows Integrated Security) for direct live-SQL reads. |
| `Sql__ConnectionString` | Optional per-consumer connection string (falls back to `MSSQL_CONNECTION_STRING`). |
| `Sql__ServerOverride` | Optional server override applied to the resolved connection. |
| `Sql__QueryTableBlocklist` | Comma/semicolon-separated tables denied for `query_table_records`. |
| `Sql__DataQueryMaxRows` | Enforced row cap for `query_table_records`; `truncated=true` means more rows existed. |
| `Sql__MigrationPageMaxRows` | Maximum page size for `list_migrations` (default 100, max 1000). |
| `Sql__DataQueryTimeoutSeconds` | Command timeout for `query_table_records`. |
| `Sql__AllowedDestructiveCommands` | Comma/semicolon-separated destructive keywords (e.g. `INSERT,UPDATE`) the server may run; everything else remains blocked. Empty = read-only SELECT. |
| `Sql__TestDatabaseConfirmed` | `true` after the resolved catalog is confirmed as a test database (unlocks data queries). |

This host exposes `get_database_info`, `query_table_records`, and
`list_migrations`. Consumers that need DAB GraphQL or REST entity reads call the
DAB server directly instead of routing through this MCP host.

---

## Runtime connect (the client)

opencode `local` (stdio) entry on the dedicated host — the environment block carries the settings:

```json
"aspnet_intel": {
  "type": "local",
  "enabled": true,
  "command": ["dotnet", "run", "--project", "D:\\RND\\ONU\\AgentMemoryMCP\\src\\Hosts\\AgentSession.MCP.AspNetIntelligenceHost\\AgentSession.MCP.AspNetIntelligenceHost.csproj"],
  "environment": {
    "Repository__Id": "midaloans",
    "MSSQL_CONNECTION_STRING": "{env:MSSQL_CONNECTION_STRING}",
    "TargetApp__SolutionRoot": "C:\\Git\\MIDALoans",
    "TargetApp__ControllersPath": "Solution/PresentationLayer/Controllers",
    "TargetApp__MigrationsPath": "MigrationsManager/Migrations",
    "TargetApp__SwaggerBaseUrl": "https://...",
    "TargetApp__ExecutionBaseUrl": "https://...",
    "Sql__TestDatabaseConfirmed": "false"
  }
}
```

Session and Memory consumers use the same shape, pointing at their own host project.

---

## Secrets & hygiene

- `MSSQL_CONNECTION_STRING` and `RequestAuth__TokenProvider__RequestBodyJson` are secrets; keep
  them in the environment / a local `.env`, never in committed files.
- `SolutionRoot` is a **local absolute path** — no mount, no container path.