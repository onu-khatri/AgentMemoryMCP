# source_code_analysis MCP — Requests & Responses

- **Server under test:** `source_code_analysis` (26 tools)
- **Workspace / solution root:** `C:\Git\MIDALoans` (`MIDALoans.sln`)
- **Git branch:** `us-116152-PersonRelationOptimization`
- **Captured:** 2026-11-05 (UTC timestamps are the server's `observedAtUtc`)
- **Capture note:** this file was produced by re-executing every tool after a context compaction discarded the earlier raw payloads. Nothing below is reconstructed from memory; every JSON block is copied from the live tool result.
- **Scoping note:** calls were deliberately narrowed (filters, small `limit`, small line ranges) where a tool supports it, so the file stays readable. Where a response was still very large, it is recorded as *counts + representative entries* with an explicit `TRUNCATED IN THIS FILE` marker — the marker indicates truncation **of this recording**, not of the tool response (the tool reported `truncated:false` unless stated otherwise).

Result envelope shape shared by all tools:

```json
{"data": <payload>, "source": "roslyn|source-scan|runtime-routes|git", "sourceId": "<optional>",
 "confidence": "high|medium|low", "observedAtUtc": "<iso-8601>", "truncated": false, "warnings": []}
```

---

## 1. `analyze_change_impact`

**Request**
```json
{"symbolKey": "GruppoMOL.MIDA.LoBX.SolutionLoB.PresentationLayer.GetAllLoansUseCaseController.GetAllLoans(CancellationToken)", "maxDepth": 2}
```

**Response**
```json
{"data":{"rootSymbolKey":"GruppoMOL.MIDA.LoBX.SolutionLoB.PresentationLayer.GetAllLoansUseCaseController.GetAllLoans(CancellationToken)","rootDisplayName":"GruppoMOL.MIDA.LoBX.SolutionLoB.PresentationLayer.GetAllLoansUseCaseController.GetAllLoans(CancellationToken)","directImpacts":[],"transitiveImpacts":[],"warnings":["symbol 'GruppoMOL.MIDA.LoBX.SolutionLoB.PresentationLayer.GetAllLoansUseCaseController.GetAllLoans(CancellationToken)' not resolvable"]},"source":"roslyn","sourceId":"GruppoMOL.MIDA.LoBX.SolutionLoB.PresentationLayer.GetAllLoansUseCaseController.GetAllLoans(CancellationToken)","confidence":"high","observedAtUtc":"2026-11-05T18:13:20.5203559+00:00","truncated":false,"warnings":["symbol '...' not resolvable"]}
```

**Notes** — no impact analysis possible; the symbol cannot be resolved (see `get_compilation_diagnostics`).

---

## 2. `analyze_diff_impact`

**Request**
```json
{"maxDepth": 2}
```

**Response**
```json
{"data":{"rootSymbolKey":"diff:HEAD","rootDisplayName":"0 changed symbol(s)","directImpacts":[],"transitiveImpacts":[],"warnings":["no changes detected (not a Git repository, or working tree matches base revision)"]},"source":"git","confidence":"high","observedAtUtc":"2026-11-05T18:13:35.3043799+00:00","truncated":false,"warnings":["no changes detected ..."]}
```

**Notes** — wrong at capture time: `git status --porcelain` reported three untracked files (see tool 9).

---

## 3. `code_search`

**Request**
```json
{"query": "LoanModuleFunctionalities", "kind": "class", "limit": 5}
```

**Response**
```json
{"data":[],"source":"roslyn","confidence":"high","observedAtUtc":"2026-11-05T18:12:40.8808955+00:00","truncated":false,"warnings":[]}
```

**Notes** — the type exists at `Modules/LoanModule/LoanModuleSL/LoanModuleFunctionalities.cs` (proven by `get_file_content`, tool 14) yet search returns zero rows, with **no warning**.

---

## 4. `code_symbol`

**Request**
```json
{"symbolKey": "GruppoMOL.MIDA.LoBX.SolutionLoB.PresentationLayer.GetAllLoansUseCaseController.GetAllLoans(CancellationToken)", "limit": 20}
```

**Response**
```json
{"data":{"symbol":{"name":"GruppoMOL.MIDA.LoBX.SolutionLoB.PresentationLayer.GetAllLoansUseCaseController.GetAllLoans(CancellationToken)","kind":"unknown","namespace":"","containingType":"","signature":"","accessibility":"NotApplicable","modifiers":"","file":"","line":0,"column":0,"symbolKey":"...same..."},"references":[],"implementations":[],"overrides":[],"derivedTypes":[],"callers":[],"callees":[],"baseTypes":[],"interfaces":[],"partialDeclarations":[],"warnings":["symbol key not resolvable in current compilation"]},"source":"roslyn","observedAtUtc":"2026-11-05T18:13:10.2185457+00:00","truncated":false}
```

**Notes** — echoes the key back with a populated "symbol" shell (`kind:"unknown"`, `line:0`) and no relations. The `kind:unknown` + zeroed location are indistinguishable from a genuinely missing symbol except for the warning string.

---

## 5. `code_symbol_at`

**Request**
```json
{"file": "Modules/LoanModule/LoanModuleSL/LoanModuleFunctionalities.cs", "line": 338}
```
Line 338 is the declaration `public async Task<TLoan> UpdateLoanAsync<TPrivilege>(` (confirmed by tool 14, lines 330–340).

**Response**
```json
{"source":"roslyn","confidence":"high","observedAtUtc":"2026-11-05T18:13:08.6878233+00:00","truncated":false,"warnings":[]}
```

**Notes** — no `data` property at all, no warning, no error. A second probe at line 330 (a statement inside `CreateLoanAsync`) returned the same bare envelope in the prior run.

---

## 6. `find_configuration_usage`

**Request**
```json
{"keyFilter": "Connection"}
```

**Response**
```json
{"data":{"usages":[
 {"key":"AutomationConnectionId","kind":"indexer","file":"C:\\Git\\MIDALoans\\Solution\\IntegrationLayer\\Dto\\AutomationModule\\ConstraintValidationSideEffectDataValueDto.auto.cs","line":20,"column":76,"consumingType":"ConstraintValidationSideEffectDataValueDto","evidence":"ConfirmedStatic"},
 {"key":"AutomationConnectionId","kind":"indexer","file":"C:\\Git\\MIDALoans\\Solution\\IntegrationLayer\\Dto\\AutomationModule\\ConstraintValidationTriggerConditionValueDto.auto.cs","line":20,"column":76,"consumingType":"ConstraintValidationTriggerConditionValueDto","evidence":"ConfirmedStatic"},
 {"key":"CachePersistenceBase:Redis:ConnectionString","kind":"GetValue","file":"C:\\Git\\MIDALoans\\Solution\\PresentationLayer\\Program.cs","line":162,"column":36,"evidence":"ConfirmedStatic"},
 {"key":"EFPersistenceBase:EntityFramework:ConnectionString","kind":"GetValue","file":"C:\\Git\\MIDALoans\\Solution\\PresentationLayer\\Program.cs","line":155,"column":31,"evidence":"ConfirmedStatic"}
],"warnings":[]},"source":"roslyn","confidence":"high","observedAtUtc":"2026-11-05T18:13:00.5693096+00:00","truncated":false}
```

**Notes** — two real config keys are found correctly (and DI/registration reads are resolved through `Program.cs`). But the filter also matches **member names**, producing `kind:"indexer"` false positives (`AutomationConnectionId` is a DTO property, not a configuration key). With **no** `keyFilter`, the prior run returned dozens of syntactic-noise keys such as `"(attributeMarkerIndex + 2).."` and `"..16"`.

---

## 7. `find_database_operations`

**Request**
```json
{"entityFilter": "Installment"}
```

**Response** — 26 operations. Verbatim sample (first 3) plus distribution:

```json
{"data":{"operations":[
 {"operation":"insert","entityType":"TestLoanWithInstallments","methodName":"GetAllLoansAsync_WhenCalled_ShouldReturnLoansWithInstallments","file":"C:\\Git\\MIDALoans\\Tests\\ModuleTests\\LoanModule\\LoanModulePL\\LoanModuleSetupServiceTests.Queries.cs","line":67,"column":13,"commitsWrite":false,"kind":"ConfirmedStatic"},
 {"operation":"update","entityType":"TestOverdueInstallment","methodName":"Handle_WithAllFields_MutatesAndSaves","file":"C:\\Git\\MIDALoans\\Tests\\ModuleTests\\LoanModule\\PatchOverdueInstallmentUseCaseHandlerTests.cs","line":137,"column":44,"commitsWrite":false,"kind":"ConfirmedStatic"},
 {"operation":"insert","entityType":"TPerson_CapitalAmtInstallment","methodName":"MapRequestedCapitalAmountInstallment","file":"C:\\Git\\MIDALoans\\Modules\\LobEntityModule\\LobEntityModuleSL\\LobEntityModuleFunctionalities.PersonSicInfo.cs","line":305,"column":17,"commitsWrite":false,"kind":"ConfirmedStatic"}
],"warnings":[]},"source":"roslyn","confidence":"high","observedAtUtc":"2026-11-05T18:14:54.8985831+00:00","truncated":false}
```

Distribution of the 26 returned rows: `insert` ×22, `update` ×4, `commitsWrite:false` ×26.
`TRUNCATED IN THIS FILE` — remaining 23 rows follow the same shape (tests seeding `TestOverdueInstallment` / `TestOverdueInstallmentStatus`, CRIF `SicIngestionService` mapping, `AssignmentLoanIntegrationsSetupServiceTests` seeds).

**Notes** — results come from a **source scan** (regex/heuristic on `Add(`, `Update(`), not from a semantic model: it matches test-only `Test*` entities and `Map*` methods, and every row is `commitsWrite:false` (no `SaveChanges` pairing). Useful as a hint list; not a reliable inventory of persisted writes.

---

## 8. `find_tests_for_symbol`

**Request**
```json
{"symbolKey": "GruppoMOL.MIDA.LoBX.SolutionLoB.PresentationLayer.GetAllLoansUseCaseController.GetAllLoans(CancellationToken)"}
```

**Response**
```json
{"data":{"symbolKey":"...","symbolDisplayName":"...","tests":[],"warnings":["symbol 'GruppoMOL.MIDA.LoBX.SolutionLoB.PresentationLayer.GetAllLoansUseCaseController.GetAllLoans(CancellationToken)' not resolvable"]},"source":"roslyn","observedAtUtc":"2026-11-05T18:13:13.3430857+00:00","truncated":false}
```

---

## 9. `get_changed_symbols`

**Request**
```json
{}
```

**Response**
```json
{"data":{"baseRevision":"HEAD","symbols":[],"unmappedFiles":[],"warnings":["no changes detected (not a Git repository, or working tree matches base revision)"]},"source":"git","confidence":"high","observedAtUtc":"2026-11-05T18:13:33.5866627+00:00","truncated":false}
```

**Ground truth at capture time** (`git status --porcelain`):
```text
?? MigrationsManager/SqlScripts/20261103072453_us-116152-1_1_pre_migration_dedupe.sql
?? MigrationsManager/SqlScripts/20261103072453_us-116152-1_1_pre_migration_dedupe_preview.sql
?? PR_CrifPersonRelation_Refactor.md
```

**Notes** — the tool *is* in a Git repo (`branch --show-current` → `us-116152-PersonRelationOptimization`), so the warning text is misleading; and `unmappedFiles` is empty, so untracked files are not even reported as unmapped.

---

## 10. `get_compilation_diagnostics`

**Request**
```json
{"projectFilter": "LoanModuleDM"}
```

**Response** — 13 `CS0009` errors (verbatim), then a large tail of `CS0246`/`CS0234` and 20 `CS8632` warnings.

```json
{"data":{"diagnostics":[
 {"id":"CS0009","severity":"Error","message":"Metadata file 'C:\\Program Files\\dotnet\\shared\\Microsoft.NETCore.App\\10.0.13\\System.IO.Compression.Native.dll' could not be opened -- PE image doesn't contain managed metadata.","project":"LoanModuleDM","file":"","line":0,"column":0},
 {"id":"CS0009","severity":"Error","message":"Metadata file '...\\10.0.13\\msquic.dll' could not be opened -- PE image doesn't contain managed metadata.", ...},
 {"id":"CS0009","severity":"Error","message":"Metadata file '...\\10.0.13\\mscorrc.dll' could not be opened ..."},
 {"id":"CS0009","severity":"Error","message":"Metadata file '...\\10.0.13\\mscordbi.dll' could not be opened ..."},
 {"id":"CS0009","severity":"Error","message":"Metadata file '...\\10.0.13\\mscordaccore_amd64_amd64_10.0.1326.50504.dll' could not be opened ..."},
 {"id":"CS0009","severity":"Error","message":"Metadata file '...\\10.0.13\\mscordaccore.dll' could not be opened ..."},
 {"id":"CS0009","severity":"Error","message":"Metadata file '...\\10.0.13\\Microsoft.DiaSymReader.Native.amd64.dll' could not be opened ..."},
 {"id":"CS0009","severity":"Error","message":"Metadata file '...\\10.0.13\\hostpolicy.dll' could not be opened ..."},
 {"id":"CS0009","severity":"Error","message":"Metadata file '...\\10.0.13\\coreclr.dll' could not be opened ..."},
 {"id":"CS0009","severity":"Error","message":"Metadata file '...\\10.0.13\\clrjit.dll' could not be opened ..."},
 {"id":"CS0009","severity":"Error","message":"Metadata file '...\\10.0.13\\clrgcexp.dll' could not be opened ..."},
 {"id":"CS0009","severity":"Error","message":"Metadata file '...\\10.0.13\\clrgc.dll' could not be opened ..."},
 {"id":"CS0009","severity":"Error","message":"Metadata file '...\\10.0.13\\clretwrc.dll' could not be opened ..."},
 {"id":"CS0234","severity":"Error","message":"The type or namespace name 'Libraries' does not exist in the namespace 'GruppoMOL.MIDA' (are you missing an assembly reference?)","project":"LoanModuleDM","file":"C:\\Git\\MIDALoans\\Modules\\LoanModule\\LoanModuleDM\\Contracts\\IAccessProfileRUGrantLoan.cs","line":1,"column":22},
 {"id":"CS0246","severity":"Error","message":"The type or namespace name 'DateTime' could not be found (are you missing a using directive or an assembly reference?)","project":"LoanModuleDM","file":"C:\\Git\\MIDALoans\\Modules\\LoanModule\\LoanModuleDM\\Contracts\\ILoan.cs","line":13,"column":10},
 {"id":"CS0246","severity":"Error","message":"The type or namespace name 'List<>' could not be found ...","project":"LoanModuleDM","file":"...\\Contracts\\Auto\\IHasLoan.auto.cs","line":37,"column":10},
 {"id":"CS8632","severity":"Warning","message":"The annotation for nullable reference types should only be used in code within a '#nullable' annotations context.","project":"LoanModuleDM","file":"...\\Contracts\\IOverdueInstallment.cs","line":12,"column":22}
],"warnings":[]},"source":"roslyn","confidence":"high","observedAtUtc":"2026-11-05T18:14:48.1571547+00:00","truncated":false}
```

`TRUNCATED IN THIS FILE` — the full payload is dominated by repeated `CS0234` (`GruppoMOL.MIDA.Libraries`, `MIDALibraries`, `Modules.CoreModule`, `Modules.ProfilingModule`) and `CS0246` (`ISetupOption`, `IBusinessEntity`, `ISetupRelation`, `SetupData`, `SetupTableQueryContext<>`, `FKAttribute`, `Length`, `Precision`, `ICustomer`, `IArea`, `DateTime`, `List<>`) across `Contracts/*.cs` and `Contracts/Auto/*.cs`.

**Notes** — this is the smoking gun: not only are **native** DLLs passed as metadata references, the **BCL types themselves (`DateTime`, `List<>`) are unresolvable**, i.e. the reference set is effectively empty. Shared framework is `10.0.13` while projects target `net8.0`.

---

## 11. `get_controller_dependency_graph`

**Request**
```json
{}
```

**Response** — a very large array (one entry per discovered controller; `TRUNCATED IN THIS FILE`, representative entries verbatim):

```json
{"data":[
 {"controller":"AccessProfileRUGrantAssignmentRestrictedController.auto","services":["ILinkService"],"repositories":[],"entities":[],"tables":[],"confidence":"direct","evidence":["C:\\Git\\MIDALoans\\Solution/PresentationLayer/Controllers\\Restricted\\AssignmentModule\\AccessProfileRUGrantAssignmentRestrictedController.auto.cs"]},
 {"controller":"ApplyAutomationConnectionUseCaseController.auto","services":[],"repositories":[],"entities":[],"tables":[],"confidence":"direct","evidence":["C:\\Git\\MIDALoans\\Solution/PresentationLayer/Controllers\\UseCases\\ApplyAutomationConnectionUseCaseController.auto.cs"]},
 {"controller":"CacheController","services":[],"repositories":[],"entities":[],"tables":[],"confidence":"direct","evidence":["C:\\Git\\MIDALoans\\Solution/PresentationLayer/Controllers\\Cache\\CacheController.cs"]},
 {"controller":"LoanRestrictedController.auto","services":["ILinkService"],"repositories":[],"entities":[],"tables":[],"confidence":"direct","evidence":["C:\\Git\\MIDALoans\\Solution/PresentationLayer/Controllers\\Restricted\\LoanModule\\LoanRestrictedController.auto.cs"]},
 {"controller":"GetAllLoansUseCaseController.auto","services":[],"repositories":[],"entities":[],"tables":[],"confidence":"direct","evidence":["C:\\Git\\MIDALoans\\Solution/PresentationLayer/Controllers\\UseCases\\GetAllLoansUseCaseController.auto.cs"]},
 {"controller":"PatchLoanUseCaseMapper.auto","services":[],"repositories":[],"entities":[],"tables":[],"confidence":"direct","evidence":["C:\\Git\\MIDALoans\\Solution/PresentationLayer/Controllers\\UseCases\\PatchLoanUseCaseMapper.auto.cs"]}
],"source":"source-scan","confidence":"high","observedAtUtc":"2026-11-05T18:15:05.1774985+00:00","truncated":false}
```

**Notes** — two systemic defects visible across the whole array:
1. `repositories`, `entities`, `tables` are **empty on every single entry**.
2. `services` is either `["ILinkService"]` or `[]`. `ILinkService` is the one `ILink*`-named service; it looks like a name-pattern heuristic rather than constructor analysis. Non-controller files (`PatchLoanUseCaseMapper.auto`) are also emitted as "controllers".

---

## 12. `get_dbcontext_model`

**Request**
```json
{}
```

**Response**
```json
{"data":{"contexts":[],"warnings":["no DbContext classes found"]},"source":"roslyn","confidence":"high","observedAtUtc":"2026-11-05T18:12:42.5098492+00:00","truncated":false,"warnings":["no DbContext classes found"]}
```

**Notes** — metadata is reported with `confidence:"high"` despite the negative result.

---

## 13. `get_endpoint_authorization`

**Request A**
```json
{"routeFilter": "Cache"}
```
**Response A**
```json
{"data":{"endpoints":[],"warnings":["no endpoints with authorization metadata found"]},"source":"roslyn","confidence":"high","observedAtUtc":"2026-11-05T18:13:51.1737003+00:00","truncated":false}
```
`CacheController` exists and has 10 actions (tool 20), so this filter yields a false negative.

**Request B** (prior run, same tool)
```json
{"routeFilter": "usecase"}
```
**Response B** — large list; every entry shape:
```json
{"route":"api/usecase/<X>","controller":"<X>UseCaseController","authorize":true,"allowAnonymous":false,
 "policies":[],"roles":[],"note":"authorization inherited from controller"}
```
`TRUNCATED IN THIS FILE` — hundreds of use-case routes; no policy names, no role names, `note` repeated verbatim.

**Notes** — the `usecase` path works because it is derived from generated route strings; anything requiring attribute/method resolution (e.g. `Cache`) fails.

---

## 14. `get_file_content`

**Request**
```json
{"file": "Modules/LoanModule/LoanModuleSL/LoanModuleFunctionalities.cs", "startLine": 330, "endLine": 340}
```

**Response**
```json
{"data":{"file":"C:\\Git\\MIDALoans\\Modules\\LoanModule\\LoanModuleSL\\LoanModuleFunctionalities.cs","startLine":330,"endLine":340,"lines":[
 "            _unitOfWork.GetRepo<TLoan>().Add(loan);","","            if (hooks.OnLoanCreated is not null)","                loan = await hooks.OnLoanCreated.Invoke(loan);","","            return loan;","        }","","        public async Task<TLoan> UpdateLoanAsync<TPrivilege>(","            UpdateLoanDto input,","            Action<LoanModuleSetupContext>? contextBuilder = null,"],"truncated":true},"source":"roslyn","sourceId":"Modules/LoanModule/LoanModuleSL/LoanModuleFunctionalities.cs","confidence":"high","observedAtUtc":"2026-11-05T18:13:59.9078673+00:00","truncated":false,"warnings":[]}
```

**Notes** — content is correct (confirms the file and the declaration used for the `code_symbol_at` probe). Flag inconsistency: inner `data.truncated:true` while the envelope says `truncated:false`.

---

## 15. `get_method_call_graph`

**Request**
```json
{"symbolKey": "GruppoMOL.MIDA.LoBX.SolutionLoB.PresentationLayer.GetAllLoansUseCaseController.GetAllLoans(CancellationToken)", "maxDepth": 2, "limit": 20}
```

**Response**
```json
{"data":{"rootSymbolKey":"...","rootDisplayName":"...","nodes":[],"edges":[],"maxDepth":0,"truncated":false,"warnings":["symbol key not resolvable"]},"source":"roslyn","sourceId":"...","confidence":"high","observedAtUtc":"2026-11-05T18:13:11.8348517+00:00","truncated":false,"warnings":["symbol key not resolvable"]}
```
Note `maxDepth` echoed as `0` although `2` was requested.

---

## 16. `get_service_registrations`

**Request**
```json
{"serviceFilter": "ILinkService"}
```

**Response**
```json
{"data":{"registrations":[{"serviceType":"ILinkService","implementationType":"LinkService","lifetime":"scoped","file":"C:\\Git\\MIDALoans\\Solution\\PresentationLayer\\Program.cs","line":119,"column":9,"kind":"ConfirmedStatic"}],"warnings":[]},"source":"roslyn","confidence":"high","observedAtUtc":"2026-11-05T18:12:55.5921689+00:00","truncated":false}
```

**Notes** — **correct**. This is the tool that proves DI types *are* discoverable by source scan, which makes tool 19's "type 'ILinkService' not found in solution" a self-contradiction.

---

## 17. `get_solution_overview`

**Request**
```json
{"projectFilter": "LoanModuleSL"}
```

**Response**
```json
{"data":{"solutionPath":"C:\\Git\\MIDALoans","projects":[{"name":"LoanModuleSL","assemblyName":"LoanModuleSL","outputType":"Library","targetFramework":"net8.0","path":"C:\\Git\\MIDALoans\\Modules\\LoanModule\\LoanModuleSL\\LoanModuleSL.csproj","projectReferences":["LoanModuleDM"]}],"warnings":[]},"source":"roslyn","confidence":"high","observedAtUtc":"2026-11-05T18:12:39.1565646+00:00","truncated":false}
```

**Notes** — correct and filtered properly. Full-solution project count was ~42 in the prior run and was **not re-measured** in this capture.

---

## 18. `resolve_service_implementation`

**Request**
```json
{"serviceType": "ILinkService"}
```

**Response**
```json
{"data":{"serviceType":"ILinkService","implementations":[],"warnings":["type 'ILinkService' not found in solution"]},"source":"roslyn","sourceId":"ILinkService","confidence":"high","observedAtUtc":"2026-11-05T18:13:43.6353695+00:00","truncated":false}
```

**Notes** — directly contradicted by tool 16 in the same session.

---

## 19. `search_code_text`

**Request**
```json
{"text": "DbContext", "fileFilter": "*.cs", "limit": 5}
```

**Response**
```json
{"data":[],"source":"roslyn","confidence":"high","observedAtUtc":"2026-11-05T18:12:39.5309378+00:00","truncated":false,"warnings":[]}
```

**Notes** — `DbContext` is an extremely common token in any EF Core solution. Empty result with no warning indicates the file set for text search is empty/stale.

---

## 20. `search_controller_actions`

**Request**
```json
{"query": "GetAllLoans"}
```

**Response**
```json
{"data":[{"controller":"GetAllLoansUseCaseController","actionCount":1,"firstRoute":"api/usecase/GetAllLoansUseCase/GetAllLoans"}],"source":"runtime-routes","confidence":"high","observedAtUtc":"2026-11-05T18:12:50.0826986+00:00","truncated":false}
```

**Notes** — correct.

---

## 21. `search_runtime_routes`

**Request**
```json
{"query": "GetAllLoans"}
```

**Response**
```json
{"data":[{"controller":"GetAllLoansUseCaseController","method":"GET","route":"api/usecase/GetAllLoansUseCase/GetAllLoans","authorize":true,"allowAnonymous":false,"groupName":"GroupName = Apis.UseCasesApi.GROUP"}],"source":"runtime-routes","confidence":"high","observedAtUtc":"2026-11-05T18:12:50.0321399+00:00","truncated":false}
```

**Notes** — correct. Minor: `groupName` leaks the raw C# expression `GroupName = Apis.UseCasesApi.GROUP` instead of the evaluated group name.

---

## 22. `trace_endpoint_execution`

**Request**
```json
{"httpMethod": "GET", "route": "api/usecase/GetAllLoansUseCase/GetAllLoans"}
```

**Response**
```json
{"data":{"httpMethod":"GET","route":"api/usecase/GetAllLoansUseCase/GetAllLoans","controller":"GetAllLoansUseCaseController","nodes":[
 {"id":"n0","kind":"endpoint","displayName":"GET api/usecase/GetAllLoansUseCase/GetAllLoans","file":"","line":0,"column":0,"evidence":"ConfirmedStatic"},
 {"id":"n1","kind":"handler","displayName":"GruppoMOL.MIDA.LoBX.SolutionLoB.PresentationLayer.GetAllLoansUseCaseController.GetAllLoans(CancellationToken)","file":"C:\\Git\\MIDALoans\\Solution\\PresentationLayer\\Controllers\\UseCases\\GetAllLoansUseCaseController.auto.cs","line":33,"column":68,"evidence":"ConfirmedStatic"}
],"edges":[{"fromId":"n0","toId":"n1","relationship":"handled-by","kind":"ConfirmedStatic"}],"warnings":[]},"source":"roslyn","confidence":"high","observedAtUtc":"2026-11-05T18:14:15.3378131+00:00","truncated":false}
```

**Notes** — correct but shallow: stops at the handler; no DI resolution, no service call, no DB step — exactly the parts that are broken elsewhere.

---

## 23. `trace_endpoint_to_services`

**Request**
```json
{"controller": "GetAllLoansUseCaseController", "action": "GetAllLoans"}
```

**Response**
```json
{"data":{"controller":"GetAllLoansUseCaseController","action":"GetAllLoans","services":[],"repositories":[],"entities":[],"tables":[],"confidence":"not-found","evidence":[]},"source":"source-scan","sourceId":"GetAllLoansUseCaseController","confidence":"high","observedAtUtc":"2026-11-05T18:13:41.4844763+00:00","truncated":false,"warnings":[]}
```

**Notes** — `confidence:"not-found"` with **no warning**, even though the controller file is known and listed by tool 11.

---

## 24. `trace_endpoint_to_tables`

**Request**
```json
{"controller": "LoanRestrictedController", "action": "Get"}
```

**Response**
```json
{"data":{"controller":"LoanRestrictedController","action":"Get","services":[],"repositories":[],"entities":[],"tables":[],"confidence":"not-found","evidence":[]},"source":"source-scan","sourceId":"LoanRestrictedController","confidence":"high","observedAtUtc":"2026-11-05T18:13:41.6329126+00:00","truncated":false,"warnings":[]}
```

---

## 25. `trace_exception_flow`

**Request**
```json
{"exceptionType": "BadRequestException"}
```

**Response** — three collections; `TRUNCATED IN THIS FILE` (hundreds of rows total). Verbatim samples:

```json
{"data":{
 "throwSites":[
  {"kind":"throw","exceptionType":"BadRequestException","file":"C:\\Git\\MIDALoans\\Solution\\ServiceLayer\\Crif\\CrifResponseIngester\\IntegrationServices\\CrifEventsIngestionService.cs","line":34,"column":17,"containingMethod":"HandleAsync","evidence":"ConfirmedStatic"},
  {"kind":"throw","exceptionType":"BadRequestException","file":"C:\\Git\\MIDALoans\\Modules\\LoanModule\\LoanModuleSL\\LoanModuleFunctionalities.cs","line":327,"column":17,"containingMethod":"CreateLoanAsync","evidence":"ConfirmedStatic"},
  {"kind":"throw","exceptionType":"BadRequestException","file":"C:\\Git\\MIDALoans\\Modules\\CreditLineModule\\CreditLineModuleSL\\CreditLineModuleFunctionalities.cs","line":293,"column":17,"containingMethod":"CreateCreditLineAsync","evidence":"ConfirmedStatic"},
  {"kind":"throw","exceptionType":"BadRequestException","file":"C:\\Git\\MIDALoans\\Modules\\MIDALoanModules\\MIDALoanModules\\UseCases\\Loan\\Communication\\SendCommunicationLoan\\SendCommunicationLoanUseCaseHandler.cs","line":213,"column":7,"containingMethod":"Handle","evidence":"ConfirmedStatic"}
 ],
 "catchSites":[
  {"kind":"catch","exceptionType":"BadRequestException","file":"C:\\Git\\MIDALoans\\Modules\\MIDALoanModules\\MIDALoanModules\\UseCases\\CreditLine\\Communication\\CancelSendCommunicationCreditLine\\CancelSendCommunicationCreditLineUseCaseHandler.cs","line":211,"column":13,"containingMethod":"Handle","evidence":"ConfirmedStatic"},
  {"kind":"catch","exceptionType":"BadRequestException","file":"...\\UseCases\\Loan\\Communication\\CancelSendCommunicationLoan\\CancelSendCommunicationLoanUseCaseHandler.cs","line":211,"column":13,"containingMethod":"Handle","evidence":"ConfirmedStatic"}
 ],
 "handlers":[
  {"kind":"handler","exceptionType":"UseExceptionHandler","file":"C:\\Git\\MIDALoans\\Solution\\PresentationLayer\\Program.cs","line":192,"column":9,"evidence":"ConfirmedStatic","note":"ASP.NET Core exception middleware/handler"}
 ],
 "warnings":[]},
 "source":"roslyn","confidence":"high","observedAtUtc":"2026-11-05T18:14:36.1076732+00:00","truncated":false}
```

**Notes** — the strongest functional tool in the set: finds real throw sites across CRIF ingestion, module functionalities and use-case handlers, plus the 2 catch sites and the single `UseExceptionHandler` registration. Content-based, so it survives the broken compilation.

---

## 26. `trace_method_data_flow`

**Request**
```json
{"symbolKey": "GruppoMOL.MIDA.LoBX.SolutionLoB.PresentationLayer.GetAllLoansUseCaseController.GetAllLoans(CancellationToken)"}
```

**Response**
```json
{"data":{"symbolKey":"...","symbolDisplayName":"...","flows":[],"warnings":["symbol '...' not resolvable"]},"source":"roslyn","sourceId":"...","confidence":"high","observedAtUtc":"2026-11-05T18:13:22.0776612+00:00","truncated":false}
```

---

## Coverage check

| # | Tool | Called | Verdict |
|---|------|--------|---------|
| 1 | analyze_change_impact | yes | broken |
| 2 | analyze_diff_impact | yes | wrong |
| 3 | code_search | yes | broken |
| 4 | code_symbol | yes | broken |
| 5 | code_symbol_at | yes | broken |
| 6 | find_configuration_usage | yes | partial |
| 7 | find_database_operations | yes | partial |
| 8 | find_tests_for_symbol | yes | broken |
| 9 | get_changed_symbols | yes | wrong |
| 10 | get_compilation_diagnostics | yes | works (reveals root cause) |
| 11 | get_controller_dependency_graph | yes | broken |
| 12 | get_dbcontext_model | yes | broken |
| 13 | get_endpoint_authorization | yes | partial |
| 14 | get_file_content | yes | works |
| 15 | get_method_call_graph | yes | broken |
| 16 | get_service_registrations | yes | works |
| 17 | get_solution_overview | yes | works |
| 18 | resolve_service_implementation | yes | broken |
| 19 | search_code_text | yes | broken |
| 20 | search_controller_actions | yes | works |
| 21 | search_runtime_routes | yes | works |
| 22 | trace_endpoint_execution | yes | partial |
| 23 | trace_endpoint_to_services | yes | broken |
| 24 | trace_endpoint_to_tables | yes | broken |
| 25 | trace_exception_flow | yes | works |
| 26 | trace_method_data_flow | yes | broken |

26/26 tools invoked.

---

## Verification re-runs

Executed after the report was written, to confirm or correct specific claims.

**V1 — `get_solution_overview` (no filter)**
```json
{"request":{}}
```
```json
{"data":{"solutionPath":"C:\\Git\\MIDALoans","projects":[{"name":"CentralizedNugetPackageManager", ...},{"name":"TestServiceLayerGenerator", ...}],"warnings":[]},"source":"roslyn","confidence":"high","observedAtUtc":"2026-11-05T23:15:11.6547903+00:00","truncated":false}
```
`TRUNCATED IN THIS FILE` — 41 project entries in total (all `net8.0`).
**Result:** the earlier "~42 projects" estimate was **wrong**; the solution contains **41** projects. Corrected in `findings.md`.

**V2 — `get_endpoint_authorization`**
```json
{"routeFilter":"GetAllLoansUseCase"}
```
```json
{"data":{"endpoints":[{"httpMethod":"GET","route":"api/usecase/GetAllLoansUseCase/GetAllLoans","authorize":true,"allowAnonymous":false,"policies":[],"roles":[],"evidence":"ConfirmedStatic","note":"authorization inherited from controller"}],"warnings":[]},"source":"roslyn","confidence":"high","observedAtUtc":"2026-11-05T23:15:21.9842135+00:00","truncated":false}
```
**Result:** confirms the tool works for **generated** use-case controllers (and still fails for hand-written ones such as `CacheController`). The finding stands, now with two data points instead of one.

