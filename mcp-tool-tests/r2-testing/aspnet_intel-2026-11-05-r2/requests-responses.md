# aspnet_intel MCP — Re-test (r2) — Requests & Responses

- **Server:** `aspnet-intelligence-mcp` v1.0.0
- **Previous run:** `../aspnet_intel-2026-11-05/`
- **Captured:** 2026-11-06 (server `observedAtUtc` 01:38–01:40 UTC)
- **Scope note:** `source_code_analysis` was explicitly excluded from this re-test (not updated).

## Tool surface changed

The callable surface was **consolidated from 35 to 17 tools**:

```text
compare_schema_sources            diff_openapi_runtime_routes
docker_logs                       docker_ps
execute_api                       generate_report
get_openapi_schema                get_server_info
get_snapshot_info                 get_snapshot_table_schema
list_dbcontexts                   list_migrations
list_openapi_documents            refresh_discovery_catalog
search_api_endpoints              search_ef_entities
validate_response_status
```

Removed / merged away: `get_mcp_capabilities`, `get_agent_environment_warnings`, `get_security_policy_summary`, `get_snapshot_status`, `get_snapshot_summary`, `get_snapshot_fingerprint`, `get_live_schema_fingerprint`, `list_model_snapshots`, `get_ef_entity_details`, `search_snapshot_tables`, `get_api_endpoint_details`, `resolve_endpoint_pattern`, `invalidate_metadata_cache`, `get_discovery_fingerprints`, `detect_pending_model_changes`, `list_pending_migrations`, `execute_api_readonly`, `execute_api_mutation`, `build_api_request_preview`, `generate_bug_report`, `generate_schema_inventory_report`, `generate_endpoint_test_scenarios`.

---

## 1. `get_server_info`

**Request** — none.

**Response**
```json
{"data":{"name":"aspnet-intelligence-mcp","version":"1.0.0","modules":["openapi","runtime-routes","ef-snapshot","migrations","drift","api-testing"],"environment":{"appReachable":true,"swaggerReachable":true,"sqlReachable":true,"testDatabaseConfirmed":true,"warnings":[]},"securityPolicy":{"writeEnabled":true,"mutationApprovalRequired":false,"deleteForbidden":true,"ddlForbidden":true,"loopbackOnly":true,"noFreeformSql":true,"testDatabaseOnly":true}},"source":"mcp-server","confidence":"high","observedAtUtc":"2026-11-06T01:38:46.9193474+00:00","truncated":false,"warnings":[]}
```
**Notes** — absorbs capabilities + environment + security policy correctly.

---

## 2. `get_snapshot_info`

**Request** — none.

**Response**
```json
{"data":{"found":true,"name":"LibDbContextModelSnapshot","assembly":"MigrationsManager","context":"LibDbContext","fingerprint":"sha256:839d45be42369842","schemas":49,"tables":698,"columns":10432,"foreignKeys":1279,"indexes":1557},"source":"ef-migration-snapshot","confidence":"high","observedAtUtc":"2026-11-06T01:38:47.4679554+00:00","fingerprint":"sha256:839d45be42369842","truncated":false,"warnings":[]}
```
**Notes** — absorbs status + summary + fingerprint + model list. Fingerprint changed from `sha256:7ccb039a01aaa81d`; column total 10025 → **10432**.

---

## 3. `get_snapshot_table_schema` (previously malformed)

**Request**
```json
{"schema":"loan","table":"B_Loan"}
```

**Response** — 24 columns, a **single** `Id`, resolved FKs:
```json
{"data":{"schema":"loan","name":"B_Loan","kind":"table","entityTypes":["GruppoMOL.MIDA.LoBX.SolutionLoB.DomainModel.Loan"],
 "columns":[{"storeColumnName":"Id","mappedPropertyNames":["Id"],"clrType":"int","storeType":"int","nullable":false,"generation":"identity","concurrencyToken":false},
            {"storeColumnName":"BankId","mappedPropertyNames":["BankId"],"clrType":"string","storeType":"nvarchar(50)","nullable":false,"maxLength":50,...},
            {"storeColumnName":"App_Version","...":"...","storeType":"rowversion","concurrencyToken":true}, "..."],
 "primaryKey":{"columns":["Id"]},
 "foreignKeys":[{"name":"FK_AreaId","columns":["AreaId"],"principalSchema":"profiling","principalTable":"S_Area","principalColumns":["Id"],"deleteBehavior":"NoAction"},
                {"name":"FK_CustomerId","columns":["CustomerId"],"principalSchema":"core","principalTable":"S_Customer","principalColumns":["Id"],"deleteBehavior":"NoAction"},
                {"name":"FK_RateTypeId","columns":["RateTypeId"],"principalSchema":"loan","principalTable":"S_RateType","principalColumns":["Id"],"deleteBehavior":"NoAction"},
                {"name":"FK_WorkflowMacrostatusId","principalSchema":"loan_workflow","principalTable":"S_WorkflowMacrostatusLoan","principalColumns":["Id"]},
                {"name":"FK_WorkflowStatusId","principalSchema":"loan_workflow","principalTable":"S_WorkflowStatusLoan","principalColumns":["Id"]},
                {"name":"FK_WorkflowTypeId","principalSchema":"loan_workflow","principalTable":"S_WorkflowTypeLoan","principalColumns":["Id"]}],
 "indexes":["..."]},"source":"ef-migration-snapshot","confidence":"high","observedAtUtc":"2026-11-06T01:38:58.5638866+00:00","fingerprint":"sha256:839d45be42369842","truncated":false,"warnings":[]}
```
`TRUNCATED IN THIS FILE` — 18 middle columns elided.

**Keyless-table check** (`dbo.ScriptData`):
```json
{"data":{"schema":"dbo","name":"ScriptData","kind":"table","entityTypes":["GruppoMOL.MIDA.Libraries.EFPersistenceBase.ScriptEntity"],"columns":[{"storeColumnName":"ResultSet",...,"storeType":"nvarchar(max)"}],"primaryKey":{"columns":[]},"foreignKeys":[],"indexes":[]},"source":"ef-migration-snapshot","confidence":"high","observedAtUtc":"2026-11-06T01:40:37.3132636+00:00","fingerprint":"sha256:839d45be42369842"}
```

**Notes** — three prior defects fixed: duplicate `Id`, `<unresolved>` FK principals, and missing `primaryKey` on keyless tables (now `{"columns":[]}`).

---

## 4. `search_ef_entities`

**Request**
```json
{"query":"B_Loan","pageSize":2}
```
**Response** — `loan.B_Loan` (24 cols) and `loan.B_Loan_Log` (8 cols, was 9), same corrected shape, `source:"ef-snapshot"`, `fingerprint:"sha256:839d45be42369842"`.

---

## 5. `list_migrations` (state filter added)

**Request**
```json
{"state":"pending"}
```
**Response**
```json
{"data":{"state":"pending","totalCount":1,"items":[{"id":"20261104165535_us-116152-1_1","className":"20261104165535_us-116152-1_1","hasDesignerModel":true,"dbContext":"typeof(LibDbContext)"}],"pendingDetectionAvailable":true},"source":"migrations","confidence":"high","observedAtUtc":"2026-11-06T01:39:34.27253+00:00","truncated":false,"warnings":[]}
```
**Notes** — `LibDbContextModelSnapshot` is **no longer** listed as a migration. Pending detection now available.

---

## 6. `search_api_endpoints` (now exposes schema names)

**Request**
```json
{"query":"GetAllLoans","pageSize":5}
```
**Response** — single endpoint; note the new `schemaName`:
```json
{"data":[{"document":"v1-loanusecases","operationId":"Get_/api/usecase/GetAllLoansUseCase/GetAllLoans","method":"GET","route":"/api/usecase/GetAllLoansUseCase/GetAllLoans","tags":["Loan"],
 "parameters":[{"name":"accessProfileId","location":"Query","required":true},{"name":"languageCode","location":"Query","required":false},{"name":"X-Auth-Request-Access-Token","location":"Header","required":false}],
 "responses":[{"statusCode":"200","contentTypes":["...16 types..."],"schemaType":"object","schemaName":"GetAllLoansUseCaseResponseDto_0"}],
 "security":[],"deprecated":false,"runtimeMatched":true}],"source":"openapi","confidence":"high","observedAtUtc":"2026-11-06T01:39:05.0303979+00:00","truncated":false,"warnings":[]}
```

---

## 7. `get_openapi_schema` (now usable)

**Request**
```json
{"document":"v1-loanusecases","name":"GetAllLoansUseCaseResponseDto_0"}
```
**Response** — component name list **plus** the resolved schema:
```json
{"data":{"names":["CancelSendCommunicationLoanUseCaseRequestDto_0","...","UpdatePlannedActivityLoanUseCaseResponseDto_0"],
 "schema":{"name":"GetAllLoansUseCaseResponseDto_0","type":"object","reference":"GetAllLoansUseCaseResponseDto_0","properties":[{"name":"items","type":"array"}]},
 "inlineSchemasOnly":false},"source":"openapi","confidence":"high","observedAtUtc":"2026-11-06T01:39:53.0919289+00:00","truncated":false,"warnings":[]}
```
`TRUNCATED IN THIS FILE` — `names` contains ~430 component schema names.

**Notes** — this is the `list_schemas` capability that was missing; the tool is now self-discovering.

---

## 8. `compare_schema_sources`

**Request**
```json
{"left":"snapshot","right":"live","table":"B_Loan"}
```
**Response**
```json
{"data":[],"source":"drift","confidence":"medium","observedAtUtc":"2026-11-06T01:38:19.502841+00:00","truncated":false,"warnings":[]}
```
**Notes** — previously returned 25 `type_mismatch` false positives (`int`/`int(4)`, `bit`/`bit(1)`, `rowversion`/`timestamp(8)`). Now empty. **No positive case could be constructed**, so detection capability is unverified (see findings).

---

## 9. `diff_openapi_runtime_routes` (templates now resolved)

**Request** — none.

**Response** — very large array; `confidence:"medium"`. Representative entries:
```json
{"data":[
 {"kind":"undocumented_endpoint","object":"DELETE /Internals/Cache/Clear","actual":"runtime-only","severity":"review","confidence":"high",...},
 {"kind":"undocumented_endpoint","object":"GET /restricted/AssignmentModule/AssignmentRestricted","actual":"runtime-only","severity":"review","confidence":"high",...},
 {"kind":"undocumented_endpoint","object":"GET /restricted/LoanModule/LoanRestricted/Find","actual":"runtime-only","severity":"review","confidence":"high",...},
 {"kind":"undocumented_endpoint","object":"POST /api/usecase/UpdateLoanUseCase/UpdateLoan","actual":"runtime-only","severity":"review","confidence":"high",...}
],"source":"drift","confidence":"medium","observedAtUtc":"2026-11-06T01:40:22.4888818+00:00","truncated":false,"warnings":[]}
```
`TRUNCATED IN THIS FILE` — several thousand entries; all `undocumented_endpoint`, all `severity:"review"`.

**Notes** — `[controller]` is now **substituted with the real controller name** (`Internals/Cache`, `AssignmentRestricted`, …). Remaining problem is volume and flat severity, not correctness.

---

## 10. `execute_api` (new consolidated endpoint executor)

**Request**
```json
{"method":"GET","route":"/api/usecase/GetAllLoansUseCase/GetAllLoans?accessProfileId=1","dryRun":true}
```
**Response**
```json
{"data":{"mode":"preview","dryRun":true,"method":"GET","route":"/api/usecase/GetAllLoansUseCase/GetAllLoans?accessProfileId=1","truncated":false,"baseUrlConfigured":true},"source":"api-testing","confidence":"high","observedAtUtc":"2026-11-06T01:39:52.1897737+00:00","truncated":false,"warnings":[]}
```
**Notes** — replaces `build_api_request_preview` + `execute_api_readonly` + `execute_api_mutation`. The internal base URL is no longer disclosed (previously `https://presentation.local-dev.gmolapps.lcl:8443`); only `baseUrlConfigured:true`.

---

## 11. `generate_report`

**Request**
```json
{"kind":"bug","findings":[{"endpoint":"GET /api/usecase/GetAllLoansUseCase/GetAllLoans","severity":"high","expected":"GET 400 validation error","actual":"GET 200 without accessProfileId","reproSteps":"1. Call endpoint without accessProfileId","recommendation":"Enforce required query parameter validation"}]}
```
**Response**
```json
{"data":"| Endpoint | Severity | Expected | Actual | Repro steps | Recommendation |\r\n|----------|----------|----------|--------|-------------|----------------|\r\n| GET /api/usecase/GetAllLoansUseCase/GetAllLoans | high | GET 400 validation error | GET 200 without accessProfileId | 1. Call endpoint without accessProfileId | Enforce required query parameter validation |\r\n","source":"api-testing","confidence":"high","observedAtUtc":"2026-11-06T01:39:52.5629867+00:00","truncated":false,"warnings":[]}
```
**Notes** — absorbs bug report + schema inventory + endpoint scenarios via `kind`.

---

## 12. `refresh_discovery_catalog` (now reports effects)

**Request**
```json
{"scope":"openapi"}
```
**Response**
```json
{"data":{"scope":"openapi","invalidated":1,"sources":[
 {"source":"ef-snapshot","fingerprint":"sha256:839d45be42369842","expiresAtUtc":"2026-11-06T01:43:47.4660271+00:00"},
 {"source":"openapi","fingerprint":"3fb085b25f998bb6c53250cd383d7728d0b0b05ee927cd845f21a5aca3731038","expiresAtUtc":"2026-11-06T01:45:12.7774663+00:00"},
 {"source":"runtime-routes","fingerprint":"0ee2c3ad105cc8d0b652ecdaac102b2c1da795253916b4ea58e09eff5ae75103","expiresAtUtc":"2026-11-06T01:44:05.0282498+00:00"}],
 "refreshedAtUtc":"2026-11-06T01:40:12.7786528+00:00"},"source":"mcp-server","confidence":"medium","observedAtUtc":"2026-11-06T01:40:12.778746+00:00","truncated":false,"warnings":[]}
```
**Notes** — absorbs `invalidate_metadata_cache` + `get_discovery_fingerprints`; **`openapi` is now fingerprinted** (previously never recorded).

---

## 13. `list_dbcontexts` / `list_openapi_documents`

```json
{"data":[{"name":"LibDbContext","role":"snapshot-owner","derivedFrom":"MigrationsManager","loaded":true,"confidence":"authoritative"},{"name":"AppDbContext","role":"registered","derivedFrom":"PersistenceLayer","loaded":true,"confidence":"source-derived"},{"name":"HighPrivilegeDbContext","role":"registered","derivedFrom":"PersistenceLayer","loaded":true,"confidence":"source-derived"}],"source":"source-derived","confidence":"medium","observedAtUtc":"2026-11-06T01:40:03.0582713+00:00","truncated":false}
```
```json
{"data":["v1-loanusecases","v1-creditlineusecases","v1-lobentityusecases"],"source":"openapi","confidence":"high","observedAtUtc":"2026-11-06T01:40:38.0313493+00:00","truncated":false}
```
**Notes** — `list_dbcontexts` confidence dropped high → **medium** (now honest: source-derived, not authoritative).

---

## 14. `validate_response_status`

**Request** `{"expectedStatus":201,"actualStatus":200}`
**Response** `{"data":{"passed":false,"expected":201,"actual":200,"message":"expected 201 but got 200"},"source":"api-testing","confidence":"high","observedAtUtc":"2026-11-06T01:40:02.9240641+00:00","truncated":false}`

---

## 15. `docker_ps` / `docker_logs`

**Requests** — none / `{"service":"presentation","tail":10}`

**Responses**
```json
{"source":"docker-compose","confidence":"low","observedAtUtc":"2026-11-06T01:40:11.8506889+00:00","truncated":false,"warnings":[],"error":{"code":"source_unavailable","message":"InvalidOperationException: Docker:ComposeProjectPath is not configured."}}
{"source":"docker-compose","confidence":"high","observedAtUtc":"2026-11-06T01:40:36.8492338+00:00","truncated":false,"warnings":[],"error":{"code":"source_unavailable","message":"Docker:ComposeProjectPath is not configured. Set it on the aspnet_intel environment."}}
```
**Notes** — still unavailable, still correct and actionable.

---

## Coverage

| # | Tool | Called | Verdict |
|---|---|---|---|
| 1 | compare_schema_sources | yes | fixed (detection unverified) |
| 2 | diff_openapi_runtime_routes | yes | partial |
| 3 | docker_logs | yes | unavailable (correct) |
| 4 | docker_ps | yes | unavailable (correct) |
| 5 | execute_api | yes (dryRun) | works |
| 6 | generate_report | yes | works |
| 7 | get_openapi_schema | yes | fixed |
| 8 | get_server_info | yes | works |
| 9 | get_snapshot_info | yes | works |
| 10 | get_snapshot_table_schema | yes (×2) | fixed |
| 11 | list_dbcontexts | yes | works |
| 12 | list_migrations | yes | fixed |
| 13 | list_openapi_documents | yes | works |
| 14 | refresh_discovery_catalog | yes | fixed |
| 15 | search_api_endpoints | yes | works |
| 16 | search_ef_entities | yes | works |
| 17 | validate_response_status | yes | works |

**17/17 tools invoked.** Non-dry-run `execute_api` was deliberately not exercised (no write needed to assess consolidation).
