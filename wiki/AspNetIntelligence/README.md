# MCP Servers — Wiki

Documentation for the local MCP servers under `Tools/McpServers/`.

## What's here

- [Overview & workflow](overview.md) — what the MCP servers do, how they work, and the end-to-end QA workflow.
- [Connection string setup](connection-string.md) — set/verify the shared `MSSQL_CONNECTION_STRING` on Windows.
- Tool reference (one page per MCP tool type):
  - [ServiceTools](tools/service-tools.md) — server info, environment, policy, discovery refresh.
  - [ApiTools](tools/api-tools.md) — Swagger discovery, endpoint search/lookup/patterns, route drift.
  - [EfTools](tools/ef-tools.md) — DbContext and entity/table discovery.
  - [SnapshotTools](tools/snapshot-tools.md) — `LibDbContextModelSnapshot` info and table schema.
  - [MigrationTools](tools/migration-tools.md) — compiled/applied/pending migrations.
  - [DriftTools](tools/drift-tools.md) — snapshot-vs-live schema drift.
  - [TestTools](tools/test-tools.md) — API preview/execution, status validation, reports.
  - [QueryTools](tools/query-tools.md) — read-only parameterized data query (separate DatabaseQuery host).
  - [DependencyTools](tools/dependency-tools.md) — endpoint → service/table tracing (separate SourceCodeAnalysis host).
  - [DiagnosticsTools](tools/diagnostics-tools.md) — environment diagnostics (part of `get_server_info`).
  - [DockerTools](tools/docker-tools.md) — compose service/container log inspection (`docker_ps`, `docker_logs`).

The AspNetIntelligence host exposes **17 tools** after the merge/remove remediation.


## The two servers

| Server | Kind | Role |
|--------|------|------|
| `aspnet_intel` | ASP.NET Core MCP (HTTP) | API/EF/snapshot/migration introspection, dependency tracing, API execution |
| `sqlserver` | DAB SQL MCP (stdio) | Read-only data access over configured tables |

Both share the single `MSSQL_CONNECTION_STRING` environment variable.