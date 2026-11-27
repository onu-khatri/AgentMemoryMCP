# QueryTools

Class: `AgentSession.MCP.DatabaseQueryHost` — read-only, parameterized SQL data retrieval. source `sql-live`.

| Tool | Purpose |
|------|---------|
| `query_table_records` | Raw single-SELECT with `@name` placeholders and a `parameters` map |
| `query_table_records_examples` | Catalog of illustrative JSON request snippets |

## Tools

### `query_table_records`
- **Purpose:** run a single, raw T-SQL `SELECT` against the **confirmed test database**, with named-placeholder parameters. Accepts `QueryRequest { sql, parameters }` and returns `TableQueryResultDto`.
- **Parameter:** `request`:
  - `sql` — the raw statement. Use `@name` placeholders for every value (filters, joins, IN lists, offsets, TOP).
  - `parameters` — a `{ name: value }` map keyed by placeholder name (without `@`). Values bind as typed `SqlParameter`; list values expand for `IN`.
- **Safety gate (server-side):** the SQL must be a single statement and, by default, read-only. `INSERT`/`UPDATE`/`DELETE`/`MERGE`/`DROP`/`TRUNCATE`/`ALTER`/`CREATE`/`EXEC`/`EXECUTE`/`CALL`/`DBCC`/`USE`/`GRANT`/`REVOKE` are blocked, and multi-statement batches/comment-smuggled statements are rejected. Commands may be opted in via `Sql:AllowedDestructiveCommands` (comma-separated).
- **Error codes:** `test_database_not_confirmed`, `invalid_filter` (safety gate / empty SQL), `database_unavailable`, `query_timeout`, `query_failed`.
- **Config:** `Sql:DataQueryMaxRows`, `DataQueryTimeoutSeconds`, `Sql:AllowedDestructiveCommands`.

### `query_table_records_examples`
- **Purpose:** return an illustrative JSON catalog of `query_table_records` request shapes (basics, joins, filters, aggregation, paging). No query is executed.
- **Returns:** `QueryExamplesDto` with `Tool`, `RequestModel`, and a list of `QueryExampleDto` (`Title`, `Purpose`, `RequestJson`).