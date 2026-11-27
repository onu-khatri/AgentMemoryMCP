# MigrationTools

Class: `AgentSession.MCP.AspNetIntelligenceHost.AspNetIntelligenceTools` — compiled, applied, and pending EF migrations. Sources `migrations`, `sql-live`.

| Tool | Purpose |
|------|---------|
| `list_migrations` | Compiled, applied, pending, or all migrations with paging |

## `list_migrations`

- **Purpose:** one migration surface for the three states.
- **Parameters:** `state` (`applied`, `pending`, `all`), `offset`, `limit`.
- **Returns:** `MigrationPageDto` (`State`, `TotalCount`, `Items`, `PendingDetectionAvailable`).
- **Errors:** `database_unavailable` when applied/pending state cannot be read.
- **Replaces:** `list_pending_migrations`.
- **Note:** snapshot model classes are excluded from compiled migrations.
