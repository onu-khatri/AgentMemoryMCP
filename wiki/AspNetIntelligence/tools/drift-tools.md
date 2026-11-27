# DriftTools

Class: `AspNetIntelligenceMcp.Tools.Schema.DriftTools` — schema drift between sources. source `drift` / `ef-migration-snapshot`.

| Tool | Purpose |
|------|---------|
| `compare_schema_sources` | Categorized differences (missing/extra table, column, type, nullability, key) |

## Tools

### `compare_schema_sources`
- **Purpose:** drift entry point. Compare two schema sources and return reason-coded `DifferenceDto`s: `missing_table`, `extra_table`, `missing_column`, `type_mismatch`, `nullability_mismatch`, `key_mismatch`.
- **Supported pair:** `left=snapshot`, `right=live`.
- **Parameters:** `left`, `right`, `schema`, `table`.
- **Errors:** `snapshot_missing` (no snapshot), `invalid_filter` (unsupported pair).
- **Notes:**
  - the host cannot compile the runtime EF model; use this tool for snapshot-vs-live drift
  - live catalog types are canonicalized (`int` not `int(4)`, `nvarchar(50)` from bytes, `decimal(18,2)` from precision/scale)
  - canonicalization covers fixed scalars, money/date/time/datetime2/datetimeoffset, char/varchar/nchar/nvarchar, binary/varbinary, decimal/numeric, float/real/double precision, rowversion/timestamp, uniqueidentifier, xml, sql_variant, hierarchyid/geography/geometry, sysname, legacy text/ntext/image, bool/guid aliases, and generic parameterized types such as `vector(1536)`
  - representation aliases such as `rowversion`/`timestamp(8)` are reported at `severity:"info"`
  - `db.B_Loan` is the reference probe: it should produce zero differences against the current snapshot
  - `diff_openapi_runtime_routes` substitutes `[controller]`/`[action]`, excludes remaining templates, assigns `info` to `/restricted` CRUD routes, and pages the result.