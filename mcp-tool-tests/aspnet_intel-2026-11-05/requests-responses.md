# aspnet_intel MCP — Requests & Responses

- **Server under test:** `aspnet-intelligence-mcp` v1.0.0 (35 tools)
- **Modules advertised:** `openapi`, `runtime-routes`, `ef-snapshot`, `migrations`, `drift`, `api-testing`
- **Workspace / solution root:** `C:\Git\MIDALoans`
- **Captured:** 2026-11-05 (UTC timestamps are the server's `observedAtUtc`)
- **Environment at capture:** `appReachable:true`, `swaggerReachable:true`, `sqlReachable:true`, `testDatabaseConfirmed:true`
- **Safety note:** no destructive call was made. `execute_api_mutation` was exercised only with `DELETE`, which the server's policy rejects before touching the app.
- **Recording note:** every JSON block below is copied from the live tool result. Large payloads are marked `TRUNCATED IN THIS FILE` with counts; the marker describes this recording, not the server response.

Envelope shape:

```json
{"data": <payload>, "source": "openapi|ef-snapshot|ef-migration-snapshot|migrations|drift|api-testing|git|docker-compose|mcp-server|source-derived|sql-live|fingerprint-store",
 "sourceId": "<optional>", "confidence": "high|medium|low", "observedAtUtc": "<iso-8601>",
 "fingerprint": "<optional>", "truncated": false, "warnings": []}
```
Errors use `{"error":{"code":"...","message":"..."}}` **instead of** `data`, but still carry `confidence:"high"`.

---

## 1. `get_mcp_capabilities`

**Request** — no parameters.

**Response**
```json
{"data":{"name":"aspnet-intelligence-mcp","version":"1.0.0","modules":["openapi","runtime-routes","ef-snapshot","migrations","drift","api-testing"]},"source":"mcp-server","confidence":"high","observedAtUtc":"2026-11-05T18:20:40.6702654+00:00","truncated":false,"warnings":[]}
```

---

## 2. `get_agent_environment_warnings`

**Request** — no parameters.

**Response**
```json
{"data":{"appReachable":true,"swaggerReachable":true,"sqlReachable":true,"testDatabaseConfirmed":true,"warnings":[]},"source":"mcp-server","confidence":"high","observedAtUtc":"2026-11-05T18:20:41.7255848+00:00","truncated":false,"warnings":[]}
```

**Notes** — accurate: the app, Swagger and SQL were all reachable, and the follow-up HTTP call proved it (tool 8 returned a real 403).

---

## 3. `get_security_policy_summary`

**Request** — no parameters.

**Response**
```json
{"data":{"writeEnabled":true,"mutationApprovalRequired":false,"deleteForbidden":true,"ddlForbidden":true,"loopbackOnly":true,"noFreeformSql":true,"testDatabaseOnly":true},"source":"mcp-server","confidence":"high","observedAtUtc":"2026-11-05T18:20:40.6714268+00:00","truncated":false,"warnings":[]}
```

**Notes** — consistent with observed behaviour: `DELETE` was rejected by `execute_api_mutation` (tool 7).

---

## 4. `get_snapshot_status`

**Request** — no parameters.

**Response**
```json
{"data":{"found":true,"name":"LibDbContextModelSnapshot","assembly":"MigrationsManager","context":"LibDbContext","fingerprint":"sha256:7ccb039a01aaa81d"},"source":"ef-migration-snapshot","confidence":"high","observedAtUtc":"2026-11-05T18:20:42.403782+00:00","truncated":false,"warnings":[]}
```

---

## 5. `get_snapshot_summary`

**Request** — no parameters.

**Response**
```json
{"data":{"schemas":49,"tables":698,"columns":10025,"foreignKeys":1279,"indexes":1557,"fingerprint":"sha256:7ccb039a01aaa81d"},"source":"ef-migration-snapshot","confidence":"high","observedAtUtc":"2026-11-05T18:20:50.2093591+00:00","fingerprint":"sha256:7ccb039a01aaa81d","truncated":false,"warnings":[]}
```

---

## 6. `get_snapshot_fingerprint`

**Request** — no parameters.

**Response**
```json
{"data":"sha256:7ccb039a01aaa81d","source":"ef-migration-snapshot","confidence":"high","observedAtUtc":"2026-11-05T18:20:50.198038+00:00","truncated":false,"warnings":[]}
```

---

## 7. `get_live_schema_fingerprint`

**Request** — no parameters.

**Response**
```json
{"data":"sha256:7ccb039a01aaa81d","source":"ef-migration-snapshot","confidence":"high","observedAtUtc":"2026-11-05T18:20:50.2065363+00:00","truncated":false,"warnings":[]}
```

**Notes** — byte-identical to tool 6 and to the snapshot fingerprint. The tool description discloses this ("currently a surrogate"), but the *name* asserts a live measurement that is not performed, and `source` is reported as `ef-migration-snapshot`, which contradicts the tool name.

---

## 8. `get_discovery_fingerprints`

**Request A** (start of session)
```json
{}
```
**Response A**
```json
{"data":{"source":"fingerprint-store","count":0,"sources":[]},"source":"mcp-server","confidence":"high","observedAtUtc":"2026-11-05T18:20:48.9264419+00:00","truncated":false,"warnings":[]}
```

**Request B** (after the other discovery tools had run, ~3 min later)
```json
{}
```
**Response B**
```json
{"data":{"source":"fingerprint-store","count":2,"sources":[
 {"source":"ef-snapshot","fingerprint":"sha256:7ccb039a01aaa81d","expiresAtUtc":"2026-11-05T18:25:57.5280955+00:00"},
 {"source":"runtime-routes","fingerprint":"ba935a3bb21011842e1fe8894037f63444254dbf96c8b276b966e0b619a877e1","expiresAtUtc":"2026-11-05T18:27:29.6651252+00:00"}
]},"source":"mcp-server","confidence":"high","observedAtUtc":"2026-11-05T18:23:31.4586952+00:00","truncated":false,"warnings":[]}
```

**Notes** — the store is lazily populated, so an early `count:0` is not a fault. However **`openapi` never appears**, even though OpenAPI was used extensively (tools 13, 18, 28, 32) and explicitly refreshed via `refresh_discovery_catalog("openapi")` (tool 30). Also: `swagger`, `migrations` and `sql-live` never appear.

---

## 9. `list_model_snapshots`

**Request** — no parameters.

**Response**
```json
{"data":[{"name":"LibDbContextModelSnapshot","assembly":"MigrationsManager","context":"LibDbContext","fingerprint":"sha256:7ccb039a01aaa81d","found":true}],"source":"ef-migration-snapshot","confidence":"high","observedAtUtc":"2026-11-05T18:20:57.5283542+00:00","truncated":false,"warnings":[]}
```

---

## 10. `list_dbcontexts`

**Request** — no parameters.

**Response**
```json
{"data":[
 {"name":"LibDbContext","role":"snapshot-owner","derivedFrom":"MigrationsManager","loaded":true,"confidence":"authoritative"},
 {"name":"AppDbContext","role":"registered","derivedFrom":"PersistenceLayer","loaded":true,"confidence":"source-derived"},
 {"name":"HighPrivilegeDbContext","role":"registered","derivedFrom":"PersistenceLayer","loaded":true,"confidence":"source-derived"}
],"source":"source-derived","confidence":"high","observedAtUtc":"2026-11-05T18:20:57.5519898+00:00","truncated":false,"warnings":[]}
```

**Notes** — the only tool that surfaces the fact that the *snapshot* belongs to `LibDbContext` while the app also has `AppDbContext` and `HighPrivilegeDbContext`. Nothing downstream uses that distinction.

---

## 11. `detect_pending_model_changes`

**Request** — no parameters.

**Response**
```json
{"data":{"status":"unavailable","reason":"Self-contained host cannot compile the runtime EF model; use compare_schema_sources (snapshot vs live) for drift."},"source":"migrations","confidence":"high","observedAtUtc":"2026-11-05T18:20:57.1263713+00:00","truncated":false,"warnings":[]}
```

**Notes** — exemplary degraded-mode behaviour: explicit `unavailable` + reason + alternative. (Contrast with the rest of the server, which reports empty results as high-confidence facts.)

---

## 12. `list_pending_migrations`

**Request** — no parameters.

**Response**
```json
{"data":["20261104165535_us-116152-1_1","LibDbContextModelSnapshot"],"source":"migrations","confidence":"high","observedAtUtc":"2026-11-05T18:21:58.8096848+00:00","truncated":false,"warnings":[]}
```

**Cross-check** — `database_query_list_applied_migrations` for the same database (`MIDA_loans_2026-09-17`) returns 205 applied ids ending with `20261015164623_US-129457_1`, `20261022105443_us-129465-1_1`. `20261104165535_us-116152-1_1` is legitimately absent → genuinely pending. `LibDbContextModelSnapshot` is **not** a migration and must not be listed.

---

## 13. `list_migrations`

**Request** — no parameters.

**Response** — 205 entries. Verbatim first/last entries:
```json
{"data":[
 {"id":"20240421184922_old-migration_1","className":"20240421184922_old-migration_1","hasDesignerModel":true,"dbContext":"typeof(LibDbContext)"},
 {"id":"20240422084129_US-39759-39831_1","className":"20240422084129_US-39759-39831_1","hasDesignerModel":true,"dbContext":"typeof(LibDbContext)"},
 {"id":"20261104165535_us-116152-1_1","className":"20261104165535_us-116152-1_1","hasDesignerModel":true,"dbContext":"typeof(LibDbContext)"},
 {"id":"LibDbContextModelSnapshot","className":"LibDbContextModelSnapshot","hasDesignerModel":false,"dbContext":"typeof(LibDbContext)"}
],"source":"migrations","confidence":"high","observedAtUtc":"2026-11-05T18:21:58.7248204+00:00","truncated":false,"warnings":[]}
```
`TRUNCATED IN THIS FILE` — 201 further migration entries elided; all follow the same shape, all `hasDesignerModel:true`, all `dbContext:"typeof(LibDbContext)"`.

**Notes** — the snapshot class is emitted as if it were a compiled migration (`hasDesignerModel:false` is the only hint). This is the source of the false positive in tool 12.

---

## 14. `search_ef_entities`

**Request**
```json
{"query": "Loan", "pageSize": 5}
```

**Response** — 5 tables (`loan.B_Loan`, `loan.B_Loan_Log`, `loan.BR_Assignment_Loan`, `loan.BR_Assignment_Loan_Log`, `loan.BR_Loan_Person`). Representative entry (`loan.B_Loan`), abridged at the column list:
```json
{"data":[{"schema":"loan","name":"B_Loan","kind":"table","entityTypes":["GruppoMOL.MIDA.LoBX.SolutionLoB.DomainModel.Loan"],
 "columns":[
  {"storeColumnName":"Id","mappedPropertyNames":["Id"],"clrType":"int","storeType":"int","nullable":true,"generation":"identity","concurrencyToken":false},
  {"storeColumnName":"Id","mappedPropertyNames":["Id"],"clrType":"int","storeType":"unknown","nullable":true,"generation":"none","concurrencyToken":false},
  {"storeColumnName":"App_CreateAccessProfileId", "...":"..."},
  {"storeColumnName":"App_Version","mappedPropertyNames":["App_Version"],"clrType":"byte[]","storeType":"rowversion","nullable":false,"generation":"none","concurrencyToken":true},
  {"storeColumnName":"BankId","mappedPropertyNames":["BankId"],"clrType":"string","storeType":"nvarchar(50)","nullable":false,"maxLength":50,"generation":"none","concurrencyToken":false}
 ],
 "primaryKey":{"columns":["Id"]},
 "foreignKeys":[{"name":"FK_AreaId","columns":["AreaId"],"principalSchema":"dbo","principalTable":"<unresolved>","principalColumns":[],"deleteBehavior":"Restrict"}],
 "indexes":[{"name":"AreaId","columns":["AreaId"],"isUnique":false}]
}],"source":"ef-snapshot","confidence":"high","observedAtUtc":"2026-11-05T18:22:07.9135693+00:00","fingerprint":"sha256:7ccb039a01aaa81d","truncated":false}
```
`TRUNCATED IN THIS FILE` — 4 further tables and ~20 columns per table elided.

**Notes** — two data-quality defects visible in every row: a **duplicate `Id` column** (one `storeType:"int"`/`generation:"identity"`, one `storeType:"unknown"`/`generation:"none"`) and **`<unresolved>` foreign-key principals** with empty `principalColumns`.

---

## 15. `search_snapshot_tables`

**Request**
```json
{"table": "Loan", "pageSize": 5}
```

**Response** — byte-identical to tool 14's payload (same 5 tables, same duplicate `Id`, same `<unresolved>` FKs, same fingerprint). Not repeated here.

---

## 16. `get_snapshot_table_schema`

**Request**
```json
{"schema": "loan", "table": "B_Loan"}
```

**Response** — single `B_Loan` object; identical field-by-field to the `B_Loan` entry in tools 14/15, including duplicate `Id` and six `<unresolved>` foreign keys. `"source":"ef-migration-snapshot"`, `"fingerprint":"sha256:7ccb039a01aaa81d"`.

---

## 17. `get_ef_entity_details`

**Request**
```json
{"schema": "loan", "table": "B_Loan"}
```

**Response** — identical content to tool 16, only `"source"` differs (`"ef-snapshot"` vs `"ef-migration-snapshot"`) and `observedAtUtc` is 0.2 s later.

**Notes** — despite being the "EF entity" tool, it returns the **migration snapshot**, not the compiled model. Confirmed by `detect_pending_model_changes` (the host cannot compile the runtime model at all).

---

## 18. `compare_schema_sources`

**Request**
```json
{"left": "snapshot", "right": "live", "table": "B_Loan"}
```

**Response** — 25 findings, all `type_mismatch`, all `severity:"review"`, all `confidence:"high"`. Full list of the (expected → actual) pairs:

```json
{"data":[
 {"kind":"type_mismatch","object":"loan.B_Loan.Id","expected":"int","actual":"int(4)",...},
 {"kind":"type_mismatch","object":"loan.B_Loan.Id","expected":"unknown","actual":"int(4)",...},
 {"kind":"type_mismatch","object":"loan.B_Loan.App_CreateAccessProfileId","expected":"int","actual":"int(4)",...},
 {"kind":"type_mismatch","object":"loan.B_Loan.App_CreateDate","expected":"datetime2(3)","actual":"datetime2(7)",...},
 {"kind":"type_mismatch","object":"loan.B_Loan.App_CreateUserId","expected":"int","actual":"int(4)",...},
 {"kind":"type_mismatch","object":"loan.B_Loan.App_UpdateAccessProfileId","expected":"int","actual":"int(4)",...},
 {"kind":"type_mismatch","object":"loan.B_Loan.App_UpdateDate","expected":"datetime2(3)","actual":"datetime2(7)",...},
 {"kind":"type_mismatch","object":"loan.B_Loan.App_UpdateUserId","expected":"int","actual":"int(4)",...},
 {"kind":"type_mismatch","object":"loan.B_Loan.App_Version","expected":"rowversion","actual":"timestamp(8)",...},
 {"kind":"type_mismatch","object":"loan.B_Loan.AreaId","expected":"int","actual":"int(4)",...},
 {"kind":"type_mismatch","object":"loan.B_Loan.BankId","expected":"nvarchar(50)","actual":"nvarchar(100)",...},
 {"kind":"type_mismatch","object":"loan.B_Loan.CustomerId","expected":"int","actual":"int(4)",...},
 {"kind":"type_mismatch","object":"loan.B_Loan.DisbursmentAmount","expected":"decimal(18,2)","actual":"decimal(9)",...},
 {"kind":"type_mismatch","object":"loan.B_Loan.DisbursmentDate","expected":"datetime2(3)","actual":"datetime2(7)",...},
 {"kind":"type_mismatch","object":"loan.B_Loan.LastStatusChangeDate","expected":"datetime2(3)","actual":"datetime2(7)",...},
 {"kind":"type_mismatch","object":"loan.B_Loan.LoanClosingDate","expected":"datetime2(3)","actual":"datetime2(7)",...},
 {"kind":"type_mismatch","object":"loan.B_Loan.LoanDuration","expected":"int","actual":"int(4)",...},
 {"kind":"type_mismatch","object":"loan.B_Loan.OnholdFlag","expected":"bit","actual":"bit(1)",...},
 {"kind":"type_mismatch","object":"loan.B_Loan.RateTypeId","expected":"int","actual":"int(4)",...},
 {"kind":"type_mismatch","object":"loan.B_Loan.RateValue","expected":"decimal(18,2)","actual":"decimal(9)",...},
 {"kind":"type_mismatch","object":"loan.B_Loan.Spread","expected":"decimal(18,2)","actual":"decimal(9)",...},
 {"kind":"type_mismatch","object":"loan.B_Loan.UrgentFlag","expected":"bit","actual":"bit(1)",...},
 {"kind":"type_mismatch","object":"loan.B_Loan.WorkflowMacrostatusId","expected":"int","actual":"int(4)",...},
 {"kind":"type_mismatch","object":"loan.B_Loan.WorkflowStatusId","expected":"int","actual":"int(4)",...},
 {"kind":"type_mismatch","object":"loan.B_Loan.WorkflowTypeId","expected":"int","actual":"int(4)",...}
],"source":"drift","confidence":"high","observedAtUtc":"2026-11-05T18:22:49.593155+00:00","truncated":false}
```

**Notes** — 100 % of columns on this table are reported as drifted. `int`→`int(4)`, `bit`→`bit(1)` and `rowversion`→`timestamp(8)` are SQL Server catalog representations/synonyms, not schema differences. Only the `datetime2(3)`→`datetime2(7)` and `nvarchar(50)`→`nvarchar(100)` pairs look like real signal — and `decimal(18,2)`→`decimal(9)` is ambiguous (precision/scale formatting vs real drift). No `missing_table`, `extra_table`, `missing_column`, `nullability_mismatch` or `key_mismatch` appeared, which is implausible for a snapshot spanning 698 tables vs a database whose applied migrations stop 12 days earlier.

---

## 19. `diff_openapi_runtime_routes`

**Request** — no parameters.

**Response** — a few hundred entries; all observed entries are `kind:"undocumented_endpoint"`, `severity:"review"`, `confidence:"high"`. Verbatim samples:
```json
{"data":[
 {"kind":"undocumented_endpoint","object":"DELETE /Internals/[controller]/Clear","actual":"runtime-only","severity":"review","confidence":"high","explanation":"Route exists in runtime/source controllers but is absent from Swagger.","recommendation":"Review whether the endpoint should be documented."},
 {"kind":"undocumented_endpoint","object":"GET /restricted/LoanModule/[controller]/{id}","actual":"runtime-only","severity":"review","confidence":"high","explanation":"...","recommendation":"..."},
 {"kind":"undocumented_endpoint","object":"GET /api/usecase/ListAllLocationCountriesUseCase/ListAllLocationCountries","actual":"runtime-only","severity":"review","confidence":"high","explanation":"...","recommendation":"..."},
 {"kind":"undocumented_endpoint","object":"POST /MaintenanceModule/DocGen/createtemplate","actual":"runtime-only","severity":"review","confidence":"high","explanation":"...","recommendation":"..."}
],"source":"drift","confidence":"high","observedAtUtc":"2026-11-05T18:22:29.6722908+00:00","truncated":false}
```
`TRUNCATED IN THIS FILE` — several hundred further entries; the overwhelming majority are generic base-controller templates.

**Notes** — (a) all entries carry the literal template token `[controller]`, which no request can ever contain — these are route *templates*, not routes; (b) `stale_documented_endpoint` was not observed in the sampled payload, so the "drift" is one-directional; (c) every entry is `severity:"review"` — no scoring of real risk.

---

## 20. `list_openapi_documents`

**Request** — no parameters.

**Response**
```json
{"data":["v1-loanusecases","v1-creditlineusecases","v1-lobentityusecases"],"source":"openapi","confidence":"high","observedAtUtc":"2026-11-05T18:22:16.3939233+00:00","truncated":false,"warnings":[]}
```

---

## 21. `search_api_endpoints`

**Request**
```json
{"query": "GetAllLoans", "pageSize": 5}
```

**Response**
```json
{"data":[{"document":"v1-loanusecases","operationId":"Get_/api/usecase/GetAllLoansUseCase/GetAllLoans","method":"GET","route":"/api/usecase/GetAllLoansUseCase/GetAllLoans","tags":["Loan"],
 "parameters":[{"name":"accessProfileId","location":"Query","required":true},{"name":"languageCode","location":"Query","required":false},{"name":"X-Auth-Request-Access-Token","location":"Header","required":false}],
 "responses":[{"statusCode":"200","contentTypes":["application/json;odata.metadata=minimal;odata.streaming=true","...15 more..."],"schemaType":"object"}],
 "security":[],"deprecated":false,"runtimeMatched":true}],"source":"openapi","confidence":"high","observedAtUtc":"2026-11-05T18:22:29.6679296+00:00","truncated":false}
```

**Notes** — correct and rich. Two caveats: `security:[]` while `runtime-routes` says `authorize:true` for the same route, and the response is inlined (`schemaType:"object"`) with no `$ref`, which is why tool 25 cannot resolve component names.

---

## 22. `get_api_endpoint_details`

**Request**
```json
{"document": "v1-loanusecases", "method": "GET", "route": "/api/usecase/GetAllLoansUseCase/GetAllLoans"}
```

**Response** — identical object to tool 21's single result.

---

## 23. `resolve_endpoint_pattern`

**Request**
```json
{"patterns": "GET */GetAllLoans"}
```

**Response** — identical object to tool 21's single result (`runtimeMatched:true`).

---

## 24. `get_openapi_schema`

Four attempts, all `not_found`:

| # | document | name | Result |
|---|---|---|---|
| a | `v1-loanusecases` | `Loan` | `{"code":"not_found","message":"schema 'Loan' not found in document 'v1-loanusecases'"}` |
| b | `v1-loanusecases` | `ProblemDetails` | `{"code":"not_found","message":"schema 'ProblemDetails' not found in document 'v1-loanusecases'"}` |
| c | `v1-loanusecases` | `GetAllLoansResponse` | `{"code":"not_found","message":"schema 'GetAllLoansResponse' not found in document 'v1-loanusecases'"}` |
| d | `v1-loanusecases` | `LoanResponse` | `{"code":"not_found","message":"schema 'LoanResponse' not found in document 'v1-loanusecases'"}` |

Verbatim (attempt b):
```json
{"source":"openapi","confidence":"high","observedAtUtc":"2026-11-05T18:22:59.5004191+00:00","truncated":false,"warnings":[],"error":{"code":"not_found","message":"schema 'ProblemDetails' not found in document 'v1-loanusecases'"}}
```

**Notes** — there is **no tool to list component-schema names**, and endpoint responses are inlined without `$ref`, so the caller has no way to discover a name that would succeed. In practice this tool is unusable on this solution.

---

## 25. `generate_schema_inventory_report`

**Request** — no parameters.

**Response** — a Markdown table over all 698 snapshot tables. Verbatim head + selected rows:
```json
{"data":"| Schema | Table | Columns | PK | FK | Indexes |\r\n|--------|-------|---------|----|----|---------|\r\n| assignment | B_Assignment | 20 | 1 | 6 | 6 |\r\n| assignment | B_Assignment_Log | 9 | 1 | 0 | 0 |\r\n| assignment | B_Assignment_Person | 16 | 1 | 3 | 3 |\r\n...| loan | B_Loan | 25 | 1 | 6 | 6 |\r\n...| shared | S_Tag | 17 | 1 | 2 | 2 |\r\n","source":"ef-migration-snapshot","confidence":"high","observedAtUtc":"2026-11-05T18:23:31.6901852+00:00","truncated":false}
```
`TRUNCATED IN THIS FILE` — ~690 further rows. Row counts are internally consistent with `get_snapshot_summary` (49 schemas / 698 tables).

---

## 26. `generate_endpoint_test_scenarios`

**Request**
```json
{"method": "GET", "route": "/api/usecase/GetAllLoansUseCase/GetAllLoans", "requiredParameters": ["accessProfileId"]}
```

**Response**
```json
{"data":[
 "GET /api/usecase/GetAllLoansUseCase/GetAllLoans — happy path with valid accessProfileId",
 "GET /api/usecase/GetAllLoansUseCase/GetAllLoans — missing/blank required parameter(s) accessProfileId",
 "GET /api/usecase/GetAllLoansUseCase/GetAllLoans — unauthenticated request",
 "GET /api/usecase/GetAllLoansUseCase/GetAllLoans — boundary values on numeric/date parameters"
],"source":"api-testing","confidence":"high","observedAtUtc":"2026-11-05T18:22:39.7626+00:00","truncated":false,"warnings":[]}
```

**Notes** — produces descriptions only (no concrete values, no expected status codes). The "boundary values on numeric/date parameters" line is emitted although `accessProfileId` is the only declared parameter.

---

## 27. `validate_response_status`

**Request**
```json
{"expectedStatus": 201, "actualStatus": 200}
```

**Response**
```json
{"data":{"passed":false,"expected":201,"actual":200,"message":"expected 201 but got 200"},"source":"api-testing","confidence":"high","observedAtUtc":"2026-11-05T18:22:39.8838008+00:00","truncated":false,"warnings":[]}
```

---

## 28. `build_api_request_preview`

**Request A**
```json
{"method": "GET", "route": "/api/usecase/GetAllLoansUseCase/GetAllLoans?accessProfileId=1"}
```
**Response A**
```json
{"data":{"method":"GET","route":"/api/usecase/GetAllLoansUseCase/GetAllLoans?accessProfileId=1","baseUrl":"https://presentation.local-dev.gmolapps.lcl:8443"},"source":"api-testing","confidence":"high","observedAtUtc":"2026-11-05T18:22:40.1069523+00:00","truncated":false,"warnings":[]}
```

**Request B**
```json
{"method": "GET", "route": "https://example.com/api/absolute"}
```
**Response B**
```json
{"source":"api-testing","confidence":"high","observedAtUtc":"2026-11-05T18:22:40.1999998+00:00","truncated":false,"warnings":[],"error":{"code":"invalid_filter","message":"route must be relative and start with '/'"} }
```

**Notes** — the relative-route guard works and query strings are preserved. The error **code** `invalid_filter` is semantically wrong (this is a route-shape validation, not a filter). The preview discloses the environment base URL.

---

## 29. `generate_bug_report`

**Request**
```json
{"findings":[
 {"endpoint":"GET /api/usecase/GetAllLoansUseCase/GetAllLoans","severity":"high","expected":"GET 400 validation error","actual":"GET 200 without required accessProfileId","reproSteps":"1. Call endpoint without accessProfileId","recommendation":"Enforce required query parameter validation"},
 {"endpoint":"DB loan.B_Loan.BankId","severity":"low","expected":"nvarchar(50)","actual":"schema returns nvarchar(100)","reproSteps":"1. Compare snapshot vs live","recommendation":"Align column length"}
]}
```

**Response**
```json
{"data":"| Endpoint | Severity | Expected | Actual | Repro steps | Recommendation |\r\n|----------|----------|----------|--------|-------------|----------------|\r\n| GET /api/usecase/GetAllLoansUseCase/GetAllLoans | high | GET 400 validation error | GET 200 without required accessProfileId | 1. Call endpoint without accessProfileId | Enforce required query parameter validation |\r\n| DB loan.B_Loan.BankId | low | nvarchar(50) | schema returns nvarchar(100) | 1. Compare snapshot vs live | Align column length |\r\n","source":"api-testing","confidence":"high","observedAtUtc":"2026-11-05T18:22:59.3483347+00:00","truncated":false,"warnings":[]}
```

**Notes** — correct rendering; severity values are passed through unvalidated (any string would be accepted).

---

## 30. `invalidate_metadata_cache`

**Request**
```json
{"cacheNamespace": "openapi"}
```

**Response**
```json
{"data":{"namespace":"openapi"},"source":"mcp-server","confidence":"high","observedAtUtc":"2026-11-05T18:23:08.6735613+00:00","truncated":false,"warnings":[]}
```

**Notes** — echoes the namespace only: no count of invalidated entries, no confirmation that anything existed. Indistinguishable from a no-op. Recovery verified: `list_openapi_documents` still worked afterwards (tool 31).

---

## 31. `refresh_discovery_catalog`

**Request**
```json
{"scope": "openapi"}
```

**Response**
```json
{"data":{"scope":"openapi","refreshedAtUtc":"2026-11-05T18:23:20.1475169+00:00"},"source":"mcp-server","confidence":"high","observedAtUtc":"2026-11-05T18:23:20.1476357+00:00","truncated":false,"warnings":[]}
```

**Follow-up** — `get_discovery_fingerprints` afterwards (tool 8B) still shows **no `openapi` entry**; `list_openapi_documents` (below) still returns the same three documents.

---

## 32. `list_openapi_documents` (post-refresh)

**Request** — no parameters.
**Response** — `{"data":["v1-loanusecases","v1-creditlineusecases","v1-lobentityusecases"],...}`. Unchanged; module healthy after invalidate+refresh.

---

## 33. `docker_ps`

**Request** — no parameters.

**Response**
```json
{"source":"docker-compose","confidence":"high","observedAtUtc":"2026-11-05T18:23:08.5843319+00:00","truncated":false,"warnings":[],"error":{"code":"source_unavailable","message":"InvalidOperationException: Docker:ComposeProjectPath is not configured."}}
```

---

## 34. `docker_logs`

**Request**
```json
{"service": "presentation", "tail": 20}
```

**Response**
```json
{"source":"docker-compose","confidence":"high","observedAtUtc":"2026-11-05T18:23:20.2699408+00:00","truncated":false,"warnings":[],"error":{"code":"source_unavailable","message":"Docker:ComposeProjectPath is not configured. Set it on the aspnet_intel environment."}}
```

**Notes** — both Docker tools fail identically and actionably. This is correct degraded behaviour, not a defect (the configuration genuinely is absent).

---

## 35. `execute_api_readonly`

**Request**
```json
{"route": "/api/usecase/GetAllLoansUseCase/GetAllLoans"}
```

**Response**
```json
{"data":{"statusCode":403,"body":"","truncated":false},"source":"api-testing","confidence":"high","observedAtUtc":"2026-11-05T18:23:23.8968704+00:00","truncated":false,"warnings":[]}
```

**Notes** — the call genuinely reached the app (403, not a connection error), confirming `appReachable:true`. No body → no PII returned. The tool does not report the request duration, and it does not surface response headers.

---

## 36. `execute_api_mutation`

**Request**
```json
{"method": "DELETE", "route": "/api/usecase/GetAllLoansUseCase/GetAllLoans"}
```

**Response**
```json
{"source":"api-testing","confidence":"high","observedAtUtc":"2026-11-05T18:23:20.0526077+00:00","truncated":false,"warnings":[],"error":{"code":"not_authorized","message":"DELETE is forbidden by the mutation policy."}}
```

**Notes** — the DELETE guard fires **before** any request is sent, which is exactly the documented contract; no state was changed. The error code `not_authorized` is misleading: this is a policy rejection, not an authentication/authorization outcome (nothing was sent, no 401/403 occurred).

---

## Coverage check

| # | Tool | Called | Verdict |
|---|------|--------|---------|
| 1 | build_api_request_preview | yes | works |
| 2 | compare_schema_sources | yes | wrong |
| 3 | detect_pending_model_changes | yes | works (honest) |
| 4 | diff_openapi_runtime_routes | yes | wrong |
| 5 | docker_logs | yes | unavailable (correct) |
| 6 | docker_ps | yes | unavailable (correct) |
| 7 | execute_api_mutation | yes | works (guard) |
| 8 | execute_api_readonly | yes | works |
| 9 | generate_bug_report | yes | works |
| 10 | generate_endpoint_test_scenarios | yes | works |
| 11 | generate_schema_inventory_report | yes | works |
| 12 | get_agent_environment_warnings | yes | works |
| 13 | get_api_endpoint_details | yes | works |
| 14 | get_discovery_fingerprints | yes | partial |
| 15 | get_ef_entity_details | yes | wrong (returns snapshot) |
| 16 | get_live_schema_fingerprint | yes | misleading |
| 17 | get_mcp_capabilities | yes | works |
| 18 | get_openapi_schema | yes | unusable (all not_found) |
| 19 | get_security_policy_summary | yes | works |
| 20 | get_snapshot_fingerprint | yes | works |
| 21 | get_snapshot_status | yes | works |
| 22 | get_snapshot_summary | yes | works |
| 23 | get_snapshot_table_schema | yes | works (data-quality issues) |
| 24 | invalidate_metadata_cache | yes | partial |
| 25 | list_dbcontexts | yes | works |
| 26 | list_migrations | yes | bug |
| 27 | list_model_snapshots | yes | works |
| 28 | list_openapi_documents | yes | works |
| 29 | list_pending_migrations | yes | bug |
| 30 | refresh_discovery_catalog | yes | partial |
| 31 | resolve_endpoint_pattern | yes | works |
| 32 | search_api_endpoints | yes | works |
| 33 | search_ef_entities | yes | works |
| 34 | search_snapshot_tables | yes | works |
| 35 | validate_response_status | yes | works |

35/35 tools invoked (36 sections: `get_discovery_fingerprints`, `build_api_request_preview`, `get_openapi_schema` and `list_openapi_documents` each got a second, follow-up invocation).

---

## Verification re-runs

**V1 — `get_snapshot_table_schema` on a keyless table**
```json
{"schema":"dbo","table":"ScriptData"}
```
```json
{"data":{"schema":"dbo","name":"ScriptData","kind":"table","entityTypes":["GruppoMOL.MIDA.Libraries.EFPersistenceBase.ScriptEntity"],"columns":[{"storeColumnName":"ResultSet","mappedPropertyNames":["ResultSet"],"clrType":"string","storeType":"nvarchar(max)","nullable":true,"generation":"none","concurrencyToken":false}],"foreignKeys":[],"indexes":[]},"source":"ef-migration-snapshot","confidence":"high","observedAtUtc":"2026-11-05T23:15:32.4045174+00:00","fingerprint":"sha256:7ccb039a01aaa81d","truncated":false,"warnings":[]}
```

**Result — two corrections:**
1. The duplicate `Id` column is **not universal**: this table has a single column and no duplicate. The claim "698 phantom columns" in `findings.md` was an over-generalisation and has been corrected to "≤ 698, unmeasured".
2. **New defect:** the `primaryKey` property is **absent entirely** here, whereas keyed tables return `"primaryKey":{"columns":[…]}`. The response shape is not stable across tables.

