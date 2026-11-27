# MCP Servers — Overview, Purpose & Workflow

## Purpose

The MCP servers turn a large, frequently-changing ASP.NET Core + EF Core + SQL Server
application into an *on-demand, queryable surface* for an AI agent, so it can:

- **discover** every API endpoint (Swagger + runtime routes) and every entity/table,
- **understand** each endpoint's contract, code, services, and database tables,
- **compare** the five truth sources and **find drift**,
- **test** endpoints safely and **validate** responses against the real database,
- **report** a deduplicated, evidence-backed bug register.

Nothing is ever dumped wholesale into the model context: results are searchable,
paginated, and byte-capped.

## What problem it solves

| Problem | How the MCP servers solve it |
|---------|------------------------------|
| 100+ endpoints can't be summarized by hand | `search_api_endpoints` search/paging + wildcard `patterns` |
| Swagger can omit hidden/legacy controllers | `diff_openapi_runtime_routes` |
| Unknown which tables an endpoint touches | `list_dbcontexts`, `search_ef_entities`, `get_snapshot_table_schema` |
| Schema/model/DB drift is invisible | `compare_schema_sources` (snapshot vs live) |
| Unsafe writes | test-DB-scoped writes, DELETE/DDL forbidden, user-approved execution plan |
| Unbounded context / secrets leakage | pagination, byte caps, redaction, loopback + bearer token |

## The five truth sources (never conflate them)

| Source | Tool(s) | Tells you | Cannot prove |
|--------|---------|-----------|--------------|
| Swagger/OpenAPI | `list_openapi_documents`, `search_api_endpoints`, `get_openapi_schema` | advertised operations + schemas | they actually behave as documented |
| Runtime routes | `diff_openapi_runtime_routes` | routes really mapped vs Swagger | business flow / exact tables |
| EF current model | `list_dbcontexts`, `search_ef_entities` | entity mapping compiled in app | DB really has that schema |
| EF migration snapshot | `get_snapshot_info`, `get_snapshot_table_schema` | last scaffolded model | runtime code identical / migration applied |
| Live SQL Server | `compare_schema_sources` (snapshot vs live), `query_table_records` | deployed schema/records now | every table is used / history correct |

## Architecture

```
       OpenCode (agent) ── api-db-agent ── skills/api-db-intelligence
              │                      │
   HTTP MCP (token)          stdio MCP
              ▼                      ▼
   aspnet_intel (ASP.NET)     sqlserver (DAB)
   read-only introspection     read-only data
   + API execution (test DB)       │
              └──────────┬─────────┘
                         ▼
                   SQL Server (shared MSSQL_CONNECTION_STRING)
```

- `aspnet_intel` is a self-contained ASP.NET Core MCP host; it reads the application's
  *source artefact paths* (controllers, migrations, snapshot) but **not** the app config.
- `sqlserver` (DAB) provides structured read-only data; its connection string and entity
  allowlist are supplied by the consuming project via `.opencode/opencode.json`.

## Real-life workflow (stage gates)

The `api-db-agent` orchestrator runs this end-to-end flow; the `api-db-intelligence`
skill defines each gate's tool mapping and exit criteria.

1. **MCP readiness** — verify the server with `get_server_info`.
2. **API discovery** — `search_api_endpoints` with wildcard `patterns` → complete endpoint set.
3. **Application analysis** — contract + injected services + tables per endpoint.
4. **Database intelligence** — schema + real test records (never fabricated).
5. **Test planning** — positive/negative/boundary/auth/authz/business scenarios.
6. **Environment validation** — `get_server_info` reports app/test-DB/token readiness.
7. **Execution plan & approval** — freeze the exact requests → **user approves**.
8. **Parallel execution** — `execute_api` GET + POST/PUT/PATCH (DELETE forbidden), batched.
9. **Result validation** — status + response-vs-DB comparison.
10. **Bug analysis** — deduplicate, classify, `generate_report(kind="bug")`.
11. **Reporting** — per-endpoint + consolidated reports under `.tmp/qa-reports/<run-id>/`.

Writes are gated: confirm the catalog is a **test database** (`get_server_info` environment +
`Sql:TestDatabaseConfirmed=true`) and approve the execution plan before any request.

## Security model (summary)

- Loopback binding + bearer token + Host allowlist.
- No freeform SQL; fixed parameterized reads only.
- Redaction everywhere (no connection string / token / PII in outputs).
- Test-DB-scoped writes; DELETE and DDL always forbidden; production never writable.