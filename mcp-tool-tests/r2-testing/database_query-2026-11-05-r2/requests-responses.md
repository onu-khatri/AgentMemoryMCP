# database_query MCP — Re-test (r2) — Requests & Responses

- **Server:** `database_query`
- **Previous run:** `../database_query-2026-11-05/`
- **Captured:** 2026-11-06 (server `observedAtUtc` 01:38–01:40 UTC)
- **Database:** `TLG-PF5R29H7 / MIDA_loans_2026-09-17`

## Tool surface changed

**10 → 3 tools:**

```text
get_database_info
list_migrations
query_table_records
```

`execute_sql` and `query_table_records_examples` were removed as recommended. **Also removed: `read_entities` and `execute_graphql`** — beyond the recommendation, which had kept them.

---

## 1. `get_database_info`

**Request** — none.

**Response**
```json
{"data":{"server":"TLG-PF5R29H7","catalog":"MIDA_loans_2026-09-17","usesIntegratedSecurity":true,"sqlReachable":true,"appliedMigrationCount":205,"latestAppliedMigrationId":"20261022105443_us-129465-1_1","pendingDetectionAvailable":false},"source":"sql-live","confidence":"high","observedAtUtc":"2026-11-06T01:38:47.0893691+00:00","databaseIdentity":"MIDA_loans_2026-09-17","truncated":false,"warnings":[]}
```
**Notes** — absorbs service health + identity + migration status, and now carries real facts (`appliedMigrationCount`, `latestAppliedMigrationId`) instead of only `reachable:true`.

---

## 2. `list_migrations`

**Request**
```json
{"state":"applied","limit":3}
```
**Response**
```json
{"data":{"state":"applied","totalCount":205,"offset":0,"limit":3,"items":["20240421184922_old-migration_1","20240422084129_US-39759-39831_1","20240422091519_US-39646-40552_1"],"appliedCount":205,"latestAppliedMigrationId":"20261022105443_us-129465-1_1","pendingDetectionAvailable":false},"source":"sql-live","confidence":"high","observedAtUtc":"2026-11-06T01:40:02.8268466+00:00","databaseIdentity":"MIDA_loans_2026-09-17","truncated":false,"warnings":[]}
```
**Notes** — absorbs `list_applied_migrations`; adds `state`, `offset`/`limit`, `totalCount`, `latestAppliedMigrationId`. Paging is now possible (previously 205 ids in one array).

---

## 3. `query_table_records` — row cap now enforced

**Request A**
```json
{"sql":"SELECT TOP (150) [Id] FROM [loan].[B_Loan] ORDER BY [Id]"}
```
**Response A**
```json
{"data":{"success":true,"columns":["Id"],"rows":[{"Id":1},{"Id":2},{"Id":3},{"Id":4},{"Id":5},{"Id":12},{"Id":13},{"Id":16}, ... ,{"Id":108}],"databaseIdentity":"MIDA_loans_2026-09-17","rowCap":100,"truncated":true},"source":"sql-live","confidence":"high","observedAtUtc":"2026-11-06T01:38:18.0517616+00:00","databaseIdentity":"MIDA_loans_2026-09-17","truncated":true,"warnings":[]}
```
**Notes** — **100 rows returned** (previously 150, and 467 for `TOP (500)`), with `rowCap:100` **and** `truncated:true` at both envelope and payload level. The advertised cap is now real and signalled.

**Request B — documented IN-list expansion**
```json
{"sql":"SELECT [Id],[Code] FROM [profiling].[S_AccessProfile] WHERE [Id] IN (@ids) ORDER BY [Id]","parameters":{"ids":[3,4]}}
```
**Response B**
```json
{"data":{"success":true,"columns":["Id","Code"],"rows":[{"Id":3,"Code":"A"},{"Id":4,"Code":"C"}],"databaseIdentity":"MIDA_loans_2026-09-17","rowCap":100,"truncated":false},"source":"sql-live","confidence":"high","observedAtUtc":"2026-11-06T01:38:32.1448462+00:00","databaseIdentity":"MIDA_loans_2026-09-17","truncated":false,"warnings":[]}
```
**Notes** — **fixed.** The array is now expanded to multiple bound values; previously this failed with SQL 245 (`'[3,4]'` bound as one string).

**Request C — multi-statement guard**
```json
{"sql":"SELECT 1 AS a; SELECT 2 AS b"}
```
**Response C**
```json
{"source":"sql-live","confidence":"medium","observedAtUtc":"2026-11-06T01:40:11.9606293+00:00","truncated":false,"warnings":[],"error":{"code":"invalid_statement","message":"Exactly one statement is required; multiple statements are blocked."}}
```

**Request D — destructive guard**
```json
{"sql":"DELETE FROM dbo.__qa_guard_probe_no_such_table"}
```
**Response D**
```json
{"source":"sql-live","confidence":"medium","observedAtUtc":"2026-11-06T01:40:12.1199115+00:00","truncated":false,"warnings":[],"error":{"code":"forbidden_by_policy","message":"'DELETE' is not a read-only SELECT and is not in the allowed destructive-commands allow-list."}}
```

**Notes** — error taxonomy fixed: `invalid_filter` → `invalid_statement` (multi-statement) and `forbidden_by_policy` (destructive). Errors now carry `confidence:"medium"` instead of `"high"`.

---

## Coverage

| # | Tool | Called | Verdict |
|---|---|---|---|
| 1 | get_database_info | yes | works |
| 2 | list_migrations | yes | works |
| 3 | query_table_records | yes (×4) | works |

**3/3 tools invoked.** Destroyed/removed tools were not called (they no longer exist).
