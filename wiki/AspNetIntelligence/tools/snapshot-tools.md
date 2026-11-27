# SnapshotTools

Class: `AgentSession.MCP.AspNetIntelligenceHost.AspNetIntelligenceTools` — `LibDbContextModelSnapshot` discovery and schema. Read-only; source `ef-migration-snapshot`.

| Tool | Purpose |
|------|---------|
| `get_snapshot_info` | Snapshot identity, fingerprint, and aggregate counts |
| `get_snapshot_table_schema` | Columns, PK, FKs, indexes for one table |

## Tools

### `get_snapshot_info`
- **Purpose:** one consolidated snapshot payload:
  - found/name/assembly/context/fingerprint
  - schemas, tables, columns, foreign keys, indexes
  - warnings for any unresolved foreign-key principal
- **Parameters:** none.
- **Replaces:** `get_snapshot_status`, `get_snapshot_summary`, `get_snapshot_fingerprint`, `list_model_snapshots`.

### `get_snapshot_table_schema`
- **Purpose:** canonical single-table reader: columns, primary key, foreign keys, indexes.
- **Parameters:** `schema`, `table`.
- **Errors:** `snapshot_missing` / `not_found`.
- **Notes:**
  - one column is emitted per store column name (no duplicate identity `Id`)
  - foreign-key principals are resolved when the principal entity is mapped
  - keyless tables return `primaryKey: { "columns": [] }`
  - owned-type columns are merged into the owning table using their `HasColumnName`
  - use `search_ef_entities` to find tables first.
