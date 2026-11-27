# EfTools

Class: `AspNetIntelligenceMcp.Tools.Schema.EfTools` — EF DbContext/entity discovery from the migration snapshot model. Read-only; source `source-derived` / `ef-snapshot`.

| Tool | Purpose |
|------|---------|
| `list_dbcontexts` | Discovered DbContexts with role + confidence |
| `search_ef_entities` | Entities (tables) by name/entity substring + schema, paged |

## Tools

### `list_dbcontexts`
- **Purpose:** the snapshot owner (`LibDbContext`) plus registration-derived contexts (`AppDbContext`, `HighPrivilegeDbContext`) with role and confidence.
- **Parameters:** none.

### `search_ef_entities`
- **Purpose:** canonical search of the snapshot model by table-name or entity-type substring and schema.
- **Parameters:** `query`, `schema`, `pageSize`, `page`.
- **Notes:**
  - identity columns are deduplicated (one `Id` per table)
  - foreign-key principals are resolved to their table and columns where mapped
  - use `get_snapshot_table_schema` to read one table's columns, PK, FKs, and indexes.