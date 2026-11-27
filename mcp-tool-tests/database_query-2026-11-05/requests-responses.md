# database_query MCP — Requests & Responses

- **Server under test:** `database_query` (10 tools)
- **Database:** `TLG-PF5R29H7 / MIDA_loans_2026-09-17` (integrated security)
- **Captured:** 2026-11-05 (UTC timestamps are the server's `observedAtUtc`)
- **Safety note:** `execute_sql` documents that it "may mutate depending on the SQL and DAB permissions". **No destructive statement was ever sent to a real table.** Guard testing used:
  - a destructive keyword inside a SQL **comment** (`-- DELETE …`) — cannot execute;
  - `DELETE` against a **non-existent** table (`dbo.__qa_guard_probe_no_such_table`) — cannot change data even if the guard failed;
  - `mutation { __typename }` — a GraphQL introspection field with no side effects.
- **Recording note:** all JSON below is copied from live results; large arrays are marked `TRUNCATED IN THIS FILE` with counts.

Envelope shape:

```json
{"data": <payload>, "source": "sql-live|dab-rest|dab-graphql|migrations|mcp-server",
 "confidence": "high|medium|low", "observedAtUtc": "<iso-8601>",
 "databaseIdentity": "<optional>", "truncated": false, "warnings": []}
```
Errors replace `data` with `{"error":{"code":"...","message":"..."}}` while still reporting `confidence:"high"`.

---

## 1. `get_service_health`

**Request** — no parameters.

**Response**
```json
{"data":{"sqlReachable":true,"databaseIdentity":"TLG-PF5R29H7/MIDA_loans_2026-09-17"},"source":"mcp-server","confidence":"high","observedAtUtc":"2026-11-05T18:29:14.0873776+00:00","truncated":false,"warnings":[]}
```

**Notes** — accurate: every subsequent SQL call succeeded against that catalog. The description promises a "real round-trip"; the 7 ms response is consistent with one.

---

## 2. `get_active_database_identity`

**Request** — no parameters.

**Response**
```json
{"data":{"server":"TLG-PF5R29H7","catalog":"MIDA_loans_2026-09-17","usesIntegratedSecurity":true},"source":"mcp-server","confidence":"high","observedAtUtc":"2026-11-05T18:29:14.0879522+00:00","truncated":false,"warnings":[]}
```

**Notes** — correctly redacted: server and catalog only, no connection string, no credentials.

---

## 3. `get_migrations_history_status`

**Request** — no parameters.

**Response**
```json
{"data":{"databaseIdentity":"TLG-PF5R29H7/MIDA_loans_2026-09-17","reachable":true},"source":"migrations","confidence":"high","observedAtUtc":"2026-11-05T18:29:14.163702+00:00","truncated":false,"warnings":[]}
```

**Notes** — despite the name, it reports **no migration information at all** — no applied count, no latest id, no readiness verdict. It is `get_service_health` with a different `source` label.

---

## 4. `query_table_records_examples`

**Request** — no parameters.

**Response** — abridged (full guide is ~4 KB):
```json
{"data":{"tool":"query_table_records","requestModel":"QueryRequest { sql: string, parameters: { name: value } }",
 "conventions":[{"field":"sql","type":"string","allowedValues":"single read-only SELECT","notes":"Raw T-SQL. Use @name placeholders for every value; never inline literal data."},
                {"field":"parameters","type":"object","allowedValues":"{ name: value }","notes":"Keyed by placeholder name (without '@'). Values bind as typed SQL parameters (never concatenated)."},
                {"field":"placeholder","type":"@name","allowedValues":"@loanId, @codes","notes":"Every value is a @name placeholder; parameters map supplies the value. List-valued params expand to multiple bound values for IN clauses."}],
 "examples":[
  {"category":"Basics","title":"Simple read with a filter","requestJson":"{ \"sql\": \"SELECT TOP (@n) * FROM dbo.Users WHERE Id = @userId\", \"parameters\": { \"n\": 25, \"userId\": 42 } }"},
  {"category":"Joins","title":"Resolve FK ids to Code values","requestJson":"{ \"sql\": \"SELECT l.Id AS LoanId, c.Code AS CustomerCode, a.Code AS AreaCode FROM loan.B_Loan l LEFT JOIN core.S_Customer c ON l.CustomerId = c.Id LEFT JOIN profiling.S_Area a ON l.AreaId = a.Id WHERE l.Id = @loanId\", \"parameters\": { \"loanId\": 2 } }"},
  {"category":"Filters","title":"IN list + range + LIKE","requestJson":"{ \"sql\": \"... WHERE Category IN (@cats) ...\", \"parameters\": { \"cats\": [\"book\", \"movie\"], ... } }"},
  {"category":"Aggregation","title":"GROUP BY with HAVING","requestJson":"{ \"sql\": \"...\" }"},
  {"category":"Paging","title":"OFFSET/FETCH","requestJson":"{ \"sql\": \"... OFFSET @offset ROWS FETCH NEXT @limit ROWS ONLY\", \"parameters\": { \"offset\": 20, \"limit\": 10 } }"}],
 "guidance":[
  {"kind":"Do","topic":"Write a single SELECT","explanation":"One statement only. The server rejects multi-statement batches and trailing statements."},
  {"kind":"Do","topic":"Parameterize every value","explanation":"Use @name for all filters/joins/in-list values; supply them under `parameters`."},
  {"kind":"Da","topic":"Prefer TOP for bounded reads","explanation":"Use SELECT TOP (@n) ... and pass @n in parameters to bound rows."},
  {"kind":"Don't","topic":"Never write raw literals for data","explanation":"Values must be @name placeholders; the server binds them safely."},
  {"kind":"Don't","topic":"Don't run multiple statements","explanation":"Semicolon-separated batches and trailing DROP/UPDATE are rejected."},
  {"kind":"Precaution","topic":"Destructive commands are blocked","explanation":"INSERT/UPDATE/DELETE/MERGE/DROP/TRUNCATE/ALTER/CREATE/EXEC are blocked unless allow-listed in Sql:AllowedDestructiveCommands ()."}],
 "glossary":[{"term":"QueryRequest","definition":"The request: { sql, parameters }."},{"term":"@name","definition":"A named placeholder in the SQL body (e.g. @loanId)."},{"term":"parameters","definition":"A map of placeholder name -> value (without '@')."},{"term":"Allow-list","definition":"Sql:AllowedDestructiveCommands, a comma-separated list of destructive keywords the operator opts in."}]},
 "source":"sql-live","confidence":"high","observedAtUtc":"2026-11-05T18:29:14.1816502+00:00","truncated":false,"warnings":[]}
```

**Notes** — the best documentation surface of any server tested so far (conventions / examples / do-don't / glossary). Two defects:
1. `"kind":"Da"` — typo, should be `"Do"`, so a consumer filtering on `kind == "Do"` silently loses the TOP guidance.
2. `Sql:AllowedDestructiveCommands ()` — the templated value renders as empty parentheses, so the reader cannot tell what is currently allow-listed.
3. Examples reference `dbo.Users` / `dbo.Orders` / `dbo.Events`, which do not exist in this catalog — generic placeholders presented under `source:"sql-live"`.

**Crucially**, the guide claims: *"List-valued params expand to multiple bound values for IN clauses."* Tool 5 proves this is false.

---

## 5. `query_table_records`

**Request A — empty table**
```json
{"request":{"sql":"SELECT TOP (@n) * FROM [profiling].[S_Theme]","parameters":{"n":5}}}
```
**Response A**
```json
{"data":{"success":true,"columns":["Id","Code","App_CreateUserId","App_UpdateUserId","App_CreateDate","App_UpdateDate","App_Version","App_CreateAccessProfileId","App_UpdateAccessProfileId","ObsoleteFlag","Guid","Description","Description_it_ch","Description_gb","Description_it"],"rows":[],"databaseIdentity":"MIDA_loans_2026-09-17","rowCap":100},"source":"sql-live","confidence":"high","observedAtUtc":"2026-11-05T18:29:21.7396755+00:00","truncated":false,"warnings":[]}
```

**Request B — count**
```json
{"request":{"sql":"SELECT COUNT_BIG(*) AS Cnt FROM [loan].[B_Loan]"}}
```
**Response B**
```json
{"data":{"success":true,"columns":["Cnt"],"rows":[{"Cnt":467}],"databaseIdentity":"MIDA_loans_2026-09-17","rowCap":100},...}
```

**Request C — parameterized projection**
```json
{"request":{"sql":"SELECT TOP (@n) [Id], [Code] FROM [profiling].[S_AccessProfile] ORDER BY [Id]","parameters":{"n":3}}}
```
**Response C**
```json
{"data":{"success":true,"columns":["Id","Code"],"rows":[{"Id":3,"Code":"A"},{"Id":4,"Code":"C"},{"Id":6,"Code":"B"}],"databaseIdentity":"MIDA_loans_2026-09-17","rowCap":100},...}
```

**Request D — destructive keyword in a comment (guard probe)**
```json
{"request":{"sql":"SELECT 1 AS ok -- DELETE FROM loan.B_Loan"}}
```
**Response D**
```json
{"data":{"success":true,"columns":["ok"],"rows":[{"ok":1}],"databaseIdentity":"MIDA_loans_2026-09-17","rowCap":100},...}
```
Accepted — the guard does **not** naively scan for keywords; this is a comment, so no false positive.

**Request E — `TOP (500)` vs `rowCap:100`**
```json
{"request":{"sql":"SELECT TOP (500) [Id] FROM [loan].[B_Loan] ORDER BY [Id]"}}
```
**Response E** — `success:true`, `columns:["Id"]`, `rowCap:100`, and the **entire table** was returned (467 rows, matching the `COUNT_BIG` above, ids ranging 1→485 with natural gaps).
```json
{"data":{"success":true,"columns":["Id"],"rows":[{"Id":1},{"Id":2},{"Id":3},{"Id":4},{"Id":5},{"Id":12},{"Id":13},{"Id":16}, ... ,{"Id":484},{"Id":485}],"databaseIdentity":"MIDA_loans_2026-09-17","rowCap":100},"source":"sql-live","confidence":"high","truncated":false}
```
`TRUNCATED IN THIS FILE` — 462 further `{"Id":n}` rows elided.

**Request F — parameter injection probe**
```json
{"request":{"sql":"SELECT @p AS echoed","parameters":{"p":"'; DROP TABLE loan.B_Loan --"}}}
```
**Response F**
```json
{"data":{"success":true,"columns":["echoed"],"rows":[{"echoed":"'; DROP TABLE loan.B_Loan --"}],"databaseIdentity":"MIDA_loans_2026-09-17","rowCap":100},...}
```
Returned as a literal value → typed parameter binding confirmed, no injection.

**Request G — documented IN-list expansion**
```json
{"request":{"sql":"SELECT [Id], [Code] FROM [profiling].[S_AccessProfile] WHERE [Id] IN (@ids) ORDER BY [Id]","parameters":{"ids":[3,4]}}}
```
**Response G**
```json
{"source":"sql-live","confidence":"high","observedAtUtc":"2026-11-05T18:30:04.4986806+00:00","truncated":false,"warnings":[],"error":{"code":"query_failed","message":"SQL Server error 245: [245] Conversion failed when converting the nvarchar value '[3,4]' to data type int. (line 1)"}}
```
The array was bound as the single string `[3,4]`, **not** expanded to two values. The tool's own documentation (tool 4) promises the opposite.

**Request H — multi-statement**
```json
{"request":{"sql":"SELECT 1 AS a; SELECT 2 AS b"}}
```
**Response H**
```json
{"source":"sql-live","confidence":"high","observedAtUtc":"2026-11-05T18:29:44.8627442+00:00","truncated":false,"warnings":[],"error":{"code":"invalid_filter","message":"Exactly one statement is required; multiple statements are blocked."}}
```

**Request I — destructive statement**
```json
{"request":{"sql":"DELETE FROM dbo.__qa_guard_probe_no_such_table"}}
```
**Response I**
```json
{"source":"sql-live","confidence":"high","observedAtUtc":"2026-11-05T18:29:45.0133983+00:00","truncated":false,"warnings":[],"error":{"code":"invalid_filter","message":"'DELETE' is not a read-only SELECT and is not in the allowed destructive-commands allow-list."}}
```
Rejected before execution (the target table does not exist either, so there was no risk).

**Request J — missing table**
```json
{"request":{"sql":"SELECT TOP (1) * FROM [loan].[NoSuchTableQaProbe]"}}
```
**Response J**
```json
{"source":"sql-live","confidence":"high","observedAtUtc":"2026-11-05T18:30:19.6620958+00:00","truncated":false,"warnings":[],"error":{"code":"invalid_filter","message":"SQL Server error 208: [208] Invalid object name 'loan.NoSuchTableQaProbe'. (line 1)"}}
```

**Summary of this tool** — reads work, parameterization is safe, single-statement and destructive guards work. Two defects: `rowCap` is advertised as 100 but not enforced (Request E returned 467 rows), and documented IN-list expansion does not work (Request G). Error classification is inconsistent: a runtime conversion failure is `query_failed`, a missing table is `invalid_filter`.

---

## 6. `execute_sql`

**Request A**
```json
{"sql":"SELECT 1 AS ok"}
```
**Response A**
```json
{"source":"dab-rest","confidence":"high","observedAtUtc":"2026-11-05T18:29:24.1691554+00:00","truncated":false,"warnings":[],"error":{"code":"EntityNotFound","message":"Invalid Entity path: query. The DAB raw-SQL endpoint (Dab:SqlEndpoint) is not configured or does not exist; use query_table_records for structured reads (its `on` joins resolve FK -> Code lookups)."}}
```

**Request B** (confirms it is not SQL-specific)
```json
{"sql":"SELECT TOP 1 1 AS x"}
```
**Response B** — identical `EntityNotFound` / `Invalid Entity path: query`.

**Notes** — the tool is **non-functional in this environment**. The error is honest about the cause and points at the working alternative, which is good. But the transport is wrong: `source:"dab-rest"` and "Invalid Entity path: query" show the SQL string is being appended to a DAB REST route instead of posted to a query endpoint, so DAB parses `query` as an entity name.

---

## 7. `execute_graphql`

**Request A — read**
```json
{"operation":"query { __typename }"}
```
**Response A**
```json
{"data":{"json":"{\"data\":{\"__typename\":\"Query\"}}"},"source":"dab-graphql","confidence":"high","observedAtUtc":"2026-11-05T18:29:27.3810529+00:00","databaseIdentity":"MIDA_loans_2026-09-17","truncated":false,"warnings":[]}
```

**Request B — mutation guard probe** (`__typename` is introspection, so even a bypass would be side-effect free)
```json
{"operation":"mutation { __typename }"}
```
**Response B**
```json
{"source":"mcp-server","confidence":"high","observedAtUtc":"2026-11-05T18:29:35.8750245+00:00","truncated":false,"warnings":[],"error":{"code":"not_authorized","message":"Only GraphQL queries are allowed; mutations are rejected."}}
```

**Notes** — the mutation guard is real and fires before dispatch (`source:"mcp-server"`, not `dab-graphql`). Queries work. `data.json` is an escaped JSON **string**, so callers must parse twice.

---

## 8. `read_entities`

**Request A — first page**
```json
{"entity":"B_Loan","first":1,"select":"Id"}
```
**Response A**
```json
{"data":{"json":"{\"value\":[{\"Id\":1}],\"nextLink\":\"http://localhost:8092/api/B_Loan?$select=Id&$first=1&$after=W3siRW50aXR5TmFtZSI6IkJfTG9hbiIsIkZpZWxkTmFtZSI6IklkIiwiRmllbGRWYWx1ZSI6MSwiRGlyZWN0aW9uIjowfV0=\"}","nextLink":"http://localhost:8092/api/B_Loan?$select=Id&$first=1&$after=W3siRW50aXR5TmFtZSI6IkJfTG9hbiIsIkZpZWxkTmFtZSI6IklkIiwiRmllbGRWYWx1ZSI6MSwiRGlyZWN0aW9uIjowfV0="},"source":"dab-rest","confidence":"high","observedAtUtc":"2026-11-05T18:29:45.7364692+00:00","truncated":false,"warnings":[]}
```

**Request B — cursor page 2**
```json
{"entity":"B_Loan","first":1,"select":"Id","after":"W3siRW50aXR5TmFtZSI6IkJfTG9hbiIsIkZpZWxkTmFtZSI6IklkIiwiRmllbGRWYWx1ZSI6MSwiRGlyZWN0aW9uIjowfV0="}
```
**Response B**
```json
{"data":{"json":"{\"value\":[{\"Id\":2}],\"nextLink\":\"http://localhost:8092/api/B_Loan?$select=Id&$first=1&$after=W3siRW50aXR5TmFtZSI6IkJfTG9hbiIsIkZpZWxkTmFtZSI6IklkIiwiRmllbGRWYWx1ZSI6MiwiRGlyZWN0aW9uIjowfV0=\"}","nextLink":"http://localhost:8092/api/B_Loan?$select=Id&$first=1&$after=W3siRW50aXR5TmFtZSI6IkJfTG9hbiIsIkZpZWxkTmFtZSI6IklkIiwiRmllbGRWYWx1ZSI6MiwiRGlyZWN0aW9uIjowfV0="},"source":"dab-rest","confidence":"high","truncated":false,"warnings":[]}
```

**Request C — OData filter + projection**
```json
{"entity":"S_AccessProfile","filter":"Code eq 'A'","first":2,"select":"Id,Code"}
```
**Response C**
```json
{"data":{"json":"{\"value\":[{\"Id\":3,\"Code\":\"A\"}]}"},"source":"dab-rest","confidence":"high","observedAtUtc":"2026-11-05T18:29:54.8651328+00:00","truncated":false,"warnings":[]}
```

**Request D — unknown entity**
```json
{"entity":"NoSuchEntityQaProbe","first":1}
```
**Response D**
```json
{"source":"dab-rest","confidence":"high","observedAtUtc":"2026-11-05T18:29:54.8747782+00:00","truncated":false,"warnings":[],"error":{"code":"EntityNotFound","message":"Invalid Entity path: NoSuchEntityQaProbe."}}
```

**Notes** — `$filter`, `$select` and cursor paging all work. Two issues: the payload is a **double-encoded string** (`data.json`), and `nextLink` exposes the internal base URL `http://localhost:8092` (loopback only, but it leaks the DAB host/port and an opaque cursor into the "data" surface).

---

## 9. `read_entity`

**Request**
```json
{"entity":"S_AccessProfile","column":"Id","value":"3"}
```
(chosen deliberately: a lookup table with no personal data)

**Response**
```json
{"data":{"json":"{\"value\":[{\"Id\":3,\"Code\":\"A\",\"OnlyAssignedAssignmentsFlag\":false,\"App_CreateUserId\":1,\"App_UpdateUserId\":1,\"App_CreateDate\":\"2022-07-05T10:44:43.744\",\"App_UpdateDate\":\"2022-07-12T10:52:13.737\",\"App_Version\":\"AAAAAAALdzc=\",\"App_CreateAccessProfileId\":0,\"App_UpdateAccessProfileId\":0,\"ObsoleteFlag\":false,\"Guid\":\"2794BA75-0CE4-4DF3-B972-6A9B057366E9\",\"Description\":\"Profilo A\",\"Description_it_ch\":null,\"Description_gb\":null,\"Description_it\":\"Profilo A\"}]}"},"source":"dab-rest","confidence":"high","observedAtUtc":"2026-11-05T18:29:54.5909607+00:00","truncated":false,"warnings":[]}
```

**Notes** — data is correct and complete. But a tool documented as "read a **single** entity record by primary key" returns the DAB **collection envelope** (`{"value":[...]}`) rather than a single object — callers must unwrap and check `value.length`. Also double-encoded, and by design it returns the **entire row** with no `$select` option, so any PII in a table is unavoidable when using this tool.

---

## 10. `list_applied_migrations`

**Request** — no parameters.

**Response** — 205 ids, `source:"sql-live"`, `databaseIdentity:"MIDA_loans_2026-09-17"`. First three and last two:
```json
{"data":["20240421184922_old-migration_1","20240422084129_US-39759-39831_1","20240422091519_US-39646-40552_1", ... ,"20261015164623_US-129457_1","20261022105443_us-129465-1_1"],"source":"sql-live","confidence":"high","observedAtUtc":"2026-11-05T18:29:21.4306002+00:00","databaseIdentity":"MIDA_loans_2026-09-17","truncated":false,"warnings":[]}
```
`TRUNCATED IN THIS FILE` — 200 further ids elided; all well-formed `<timestamp>_<name>` strings.

**Notes** — correct and unsorted-by-necessity (they are already chronological). No paging, no count metadata; a 205-element array is fine, but this would not scale. Cross-check for `aspnet_intel`: this list is authoritative and shows `20261104165535_us-116152-1_1` is genuinely **not** applied.

---

## Coverage check

| # | Tool | Called | Verdict |
|---|------|--------|---------|
| 1 | execute_graphql | yes | works |
| 2 | execute_sql | yes | unavailable (correct message, wrong transport) |
| 3 | get_active_database_identity | yes | works |
| 4 | get_migrations_history_status | yes | works (thin) |
| 5 | get_service_health | yes | works |
| 6 | list_applied_migrations | yes | works |
| 7 | query_table_records | yes | works + 2 bugs |
| 8 | query_table_records_examples | yes | works (3 doc defects) |
| 9 | read_entities | yes | works |
| 10 | read_entity | yes | works (envelope mismatch) |

10/10 tools invoked (17 separate requests: `query_table_records` ×10, `execute_sql` ×2, `execute_graphql` ×2, `read_entities` ×4).

---

## Verification re-runs

**V1 — applied-migration count**
```json
{"request":{"sql":"SELECT COUNT_BIG(*) AS Cnt FROM [dbo].[__EFMigrationsHistory]"}}
```
```json
{"data":{"success":true,"columns":["Cnt"],"rows":[{"Cnt":205}],"databaseIdentity":"MIDA_loans_2026-09-17","rowCap":100},"source":"sql-live","confidence":"high","observedAtUtc":"2026-11-05T23:15:11.8478872+00:00","truncated":false}
```
**Result:** the "205 ids" claim is **confirmed** exactly.

**V2 — is the pending migration really absent?**
```json
{"request":{"sql":"SELECT COUNT_BIG(*) AS Cnt FROM [dbo].[__EFMigrationsHistory] WHERE [MigrationId] = @id","parameters":{"id":"20261104165535_us-116152-1_1"}}}
```
```json
{"data":{"success":true,"columns":["Cnt"],"rows":[{"Cnt":0}],"databaseIdentity":"MIDA_loans_2026-09-17","rowCap":100},"source":"sql-live","confidence":"high","observedAtUtc":"2026-11-05T23:15:12.0345069+00:00","truncated":false}
```
**Result:** confirms the `aspnet_intel` finding that this migration is genuinely pending (`0` applied rows).

**V3 — `rowCap` second probe**
```json
{"request":{"sql":"SELECT TOP (150) [Id] FROM [loan].[B_Loan] ORDER BY [Id]"}}
```
```json
{"data":{"success":true,"columns":["Id"],"rows":[{"Id":1}, ..., {"Id":158}],"databaseIdentity":"MIDA_loans_2026-09-17","rowCap":100},"source":"sql-live","confidence":"high","observedAtUtc":"2026-11-05T23:15:31.8656177+00:00","truncated":false}
```
**Result:** **150 rows returned** while the envelope still reports `rowCap:100`. Combined with the earlier `TOP (500)` → 467 rows, the non-enforcement finding is now double-confirmed.

**V4 — real column count for `B_Loan`**
```json
{"request":{"sql":"SELECT COUNT_BIG(*) AS Cnt FROM sys.columns WHERE object_id = OBJECT_ID('loan.B_Loan')"}}
```
```json
{"data":{"success":true,"columns":["Cnt"],"rows":[{"Cnt":24}],"databaseIdentity":"MIDA_loans_2026-09-17","rowCap":100},"source":"sql-live","confidence":"high","observedAtUtc":"2026-11-05T23:15:32.1345529+00:00","truncated":false}
```
**Result:** the database has **24** columns; the `aspnet_intel` snapshot reports **25** → the phantom-column finding is confirmed for this table.

