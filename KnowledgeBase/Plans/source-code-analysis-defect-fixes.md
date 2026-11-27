---
kind: implementation-plan
status: Implemented
scope: defect-fix
change: source-code-analysis-defect-fixes
task: fix-source-code-analysis-correctness
created_at: 2026-11-06
plan_version: 1
approved_by: user
approved_at: 2026-11-06
implemented_at: 2026-11-06
sequence: 3
---

# Plan B — Fix `source_code_analysis` correctness and evidence quality (16-tool surface)

## Goal

Make the final 16 tools trustworthy on a real .NET solution. Plan C removed the three low-value
tools; Plan A merged the remaining duplicates. This plan fixes what those tools actually return.

- **P0 semantic trust:** resolve project references, target-framework reference packs, NuGet compile
  assets, implicit/global usings, and project references; eliminate native `CS0009` and duplicate
  `CS1704` infrastructure failures.
- **P0 honest results:** add explicit `status`, readiness, and confidence; no empty high-confidence
  results; invalid/ambiguous keys return errors.
- **P1 correct navigation:** `code_search` spans all projects; `search_code_text` handles globs;
  `code_symbol` resolves document IDs and display signatures; `get_file_content` reports truncation
  consistently.
- **P1 correct graph/impact:** real symbol keys for impacts, incoming/outgoing graph, bounded data
  flow, worktree/untracked Git handling.
- **P1 correct ASP.NET/EF:** real controllers/routes/auth, semantic DI, endpoint→service→table
  tracing, semantics-checked EF operations.
- **P2 correct diagnostics/config/exceptions:** infrastructure diagnostics separated, config
  receivers verified, paging on heavy tools.
- **P2 tests that fail when analysis is broken**, not only shape assertions.

**Read-only constraint:** no restore/build/test/app execution and no Git mutation. Reading an
existing `obj/project.assets.json` is allowed; missing assets produce `degraded`, not silent empty
results. (rule 2)

## Own-review findings beyond the report

| Priority | Finding | Evidence |
|---|---|---|
| P0 | The surface was 27, not 26; the report omitted `get_source_code`. Plan A removes it into `code_symbol`. | `findings.md:3`; `SourceCodeAnalysisToolNames.cs:5-39`; `SourceCodeAnalysisManifestTests.cs:21,44` |
| P0 | `code_search` only searches the first project. | `CodeSearchService.cs:22-24` |
| P0 | `search_code_text` treats `fileFilter` as a substring, so `*.cs` matches nothing. | `SourceCodeReaderService.cs:65` |
| P0 | All of `/obj/` is excluded, so SDK implicit/global usings are missing; references alone cannot fix `DateTime`/`List<>`. | `SolutionWorkspace.cs:306-327` |
| P0 | Host `AppDomain` assemblies create duplicate `CS1704` references in addition to `CS0009`. | `SolutionWorkspace.cs:339-351` |
| P1 | Change-impact references use file paths as symbol keys, collapsing dedupe/transitive resolution. | `ChangeImpactService.cs:169-183` |
| P1 | Git only checks a `.git` directory and only runs `git diff`; worktrees/untracked files are missed. | `GitDiffService.cs:25,29` |
| P1 | Dependency/controller scans emit every `.cs` file in the folder, including mappers. | `DependencyScanner.cs:63-77` |
| P1 | Endpoint tracing uses `param.Type.Name` and file-only DB scoping. | `EndpointTraceService.cs:72,130` |
| P1 | EF operations match any `Add`/`Update`/`Remove`, including `List<T>.Add` and tests. | `DbContextModelService.cs:91-124` |
| P1 | Configuration discovery treats every element access as a config key. | `ConfigurationUsageService.cs:58-75` |
| P2 | Empty results default to `confidence:"high"`; `CodeSymbolAt` could return no `data`. | `SourceCodeAnalysisCapabilities.cs:36,50`; `ToolResult.cs:11` |
| P2 | Tests pass with unresolved types and do not gate on diagnostics/readiness. | `TestDiscoveryServiceTests.cs:50-60`; baseline 111 passed |

## Changes

### B1 — Semantic foundation

#### `src/AgentSession.MCP.Core/Tooling/ToolResult.cs` — Modify

**Why (rule 6, 10):** Add an explicit status/snapshot signal to every result without breaking
existing callers.

**Contract impact:** Additive optional `Status` and `SnapshotId`; existing `Ok`/`Fail` call sites
remain valid.

**Done when:** `Ok` accepts `status = "ok"` and `snapshotId`; `Fail` sets `status:"error"`; SCA
capabilities always pass a status; non-SCA modules keep their current behavior.

#### `src/Modules/SourceCodeAnalysis/AgentSession.MCP.SourceCodeAnalysis/Roslyn/ProjectLoadInfo.cs` — Add

**Why (rule 2, 7):** Replace substring csproj parsing with a normalized project model.

**Done when:** Capture path, SDK, target framework(s), `AssemblyName`, `OutputType`, `RootNamespace`,
`ImplicitUsings`, `Nullable`, `LangVersion`, `DefineConstants`, project/package/framework/reference
items, compile/using items, and `project.assets.json` presence. Emit warnings for unresolved
`$(...)` values instead of guessing.

#### `src/Modules/SourceCodeAnalysis/AgentSession.MCP.SourceCodeAnalysis/Roslyn/ReferenceAssemblyResolver.cs` — Add

**Why (rule 2, 7):** This is the root-cause fix for the report's `CS0009`/`CS0246` wall.

**Done when:**
- Resolve `Microsoft.NETCore.App.Ref`, `Microsoft.AspNetCore.App.Ref`, and
  `Microsoft.WindowsDesktop.App.Ref` for the project's target framework, not the host runtime.
- Read `obj/project.assets.json` and add compile assets for direct/transitive NuGet packages.
- Fall back to the global NuGet cache/Directory.Packages.props; emit `PROJECT_NOT_RESTORED` when
  assets are absent.
- Add explicit managed `Reference` HintPaths.
- Filter every candidate with `PEReader.HasMetadata`; skip native/`.resources.dll` files.
- De-duplicate by assembly simple name; prefer reference-pack/package compile assets.
- Do not add host `AppDomain` assemblies unless no reference pack exists; warn and mark degraded.
- Cache by target framework + assets fingerprint.

**Coverage:** native `coreclr.dll` ignored; net8 project uses net8 refs while host is net10; EF Core
compile asset found; duplicate `System.*` resolved once; missing assets warns; project references
still wire by path.

#### `src/Modules/SourceCodeAnalysis/AgentSession.MCP.SourceCodeAnalysis/Roslyn/GlobalUsingsProvider.cs` — Add

**Why (rule 7):** The SDK-generated `*.GlobalUsings.g.cs` lives under `obj/`, which is excluded; this
is why BCL type names fail even when reference assemblies exist.

**Done when:** Synthesize implicit usings for the SDK (base/Web/Worker), apply explicit
`<Using Include/Remove>` items, include an existing generated global-usings file once, and set
parse/nullable options from the project model. Use a synthetic document named
`__sca_global_usings.g.cs`; never write to disk.

#### `src/Modules/SourceCodeAnalysis/AgentSession.MCP.SourceCodeAnalysis/Roslyn/SolutionWorkspace.cs` — Modify

**Why (rule 2, 7):** Rebuild the workspace on the normalized model and per-project references.

**Done when:**
- Discover projects through `ProjectLoadInfo`; honor `.sln`/`.slnx` when present, otherwise keep
  the csproj walk.
- Attach per-project references from `ReferenceAssemblyResolver` and the synthetic global-usings
  document.
- Cache compilations per snapshot; clear on rebuild.
- Use directory-boundary project ownership.
- Include source, csproj, `Directory.Build.props`, `Directory.Packages.props`, `global.json`, and
  `project.assets.json` in the fingerprint.
- Bump the index schema and persist the richer load model.

#### `src/Modules/SourceCodeAnalysis/AgentSession.MCP.SourceCodeAnalysis/Roslyn/AnalysisReadinessService.cs` — Add

**Why (rule 5, 10):** Agents need one honest "can I trust this?" signal.

**Done when:** Return `ok`, `degraded`, or `unavailable` with snapshot ID, project/document counts,
infrastructure vs user diagnostic counts, restore/global-usings status, and actionable warnings.
`ok` requires no unresolved-reference errors. Cache per snapshot.

#### `src/Modules/SourceCodeAnalysis/AgentSession.MCP.SourceCodeAnalysis/Roslyn/SymbolIndex.cs` — Add

**Why (rule 4, 7):** Every service rescans all projects and symbols; resolution is inconsistent.

**Done when:** Per snapshot, index doc-comment IDs, display signatures, simple names to candidates,
documents, compilations, and file/line→symbol. Build once and reuse.

#### `src/Modules/SourceCodeAnalysis/AgentSession.MCP.SourceCodeAnalysis/Roslyn/SymbolResolver.cs` — Add

**Why (rule 4, 6):** One key contract for every symbol tool and test.

**Done when:** Resolve `T:`/`M:`/`P:`/`F:` doc IDs, fully qualified display signatures (including the
report's `Namespace.Type.Method(CancellationToken)`), and simple names. Exact keys win; ambiguity
returns candidate keys; misses return `symbol_not_found`; file+line returns the enclosing symbol.
No `kind:"unknown"` shell at line 0.

#### `src/Hosts/AgentSession.MCP.SourceCodeAnalysisHost/SourceCodeAnalysisWarmupService.cs` — Modify

**Why (rule 10):** Warmup currently swallows every exception, so a broken workspace looks healthy.

**Done when:** Record failures in readiness, log the exception, and let the next tool return
`status:"degraded"` with the same reason. Successful warmup records the snapshot ID.

### B2 — Status, confidence, and paging contract

#### `src/Modules/SourceCodeAnalysis/AgentSession.MCP.SourceCodeAnalysis.Contracts/SourceCodeAnalysisDtos.cs` — Modify

**Why (rule 4, 6, 8):** Results must carry readiness, match quality, paging, and truncation.

**Done when:** Add `AnalysisReadinessDto`, `SymbolResolutionDto`, `CodeSymbolResultDto`,
`RouteInfoDto`, `ChangeImpactReportDto`, and `CompilationDiagnosticsSummaryDto`; add optional project/
assembly/total/next/sha fields where useful. Keep all additions optional/init-only.

#### `src/Modules/SourceCodeAnalysis/AgentSession.MCP.SourceCodeAnalysis/Capabilities/SourceCodeAnalysisCapabilities.cs` — Modify

**Why (rule 5, 6):** Every method currently returns `Ok(...)` with default high confidence and no
status (`SourceCodeAnalysisCapabilities.cs:36,50`).

**Done when:**
- Every method reads readiness and passes snapshot ID.
- Success with `ok` readiness → `status:"ok"`.
- Partial/degraded data → `status:"degraded"`, low confidence, readiness warnings.
- Empty results → `status:"not-found"`, low confidence, reason.
- Invalid/ambiguous input → `ToolResult.Fail` with a typed code.
- No tool returns null `Data` without an error.

### B3 — Navigation, search, and source

#### `CodeSearchService.cs` — Modify

**Why (rule 4, 6, 7):** It searches only the first project (`:22-24`) and creates a shell for
unresolved keys (`:267-271`).

**Done when:** Use `SymbolIndex` across all projects; support project/kind filters, limit/offset,
match metadata, and typed resolution. `code_symbol` uses `SymbolResolver`; include source and tests
when requested; unresolved/ambiguous keys never return a fake symbol.

#### `SourceCodeReaderService.cs` — Modify

**Why (rule 4, 6, 8):** `fileFilter` is a substring (`:65`), and inner `truncated` disagrees with the
envelope (`:160`).

**Done when:** Glob/substring file filters; project/symbol metadata on text hits; paging; empty/
no-index reasons; `TotalLines`/`NextStartLine`/`Sha256`; consistent envelope truncation; out-of-root
and ambiguous suffix paths return typed errors.

#### `SolutionOverviewService.cs` — Modify

**Why (rule 4, 10):** Overview is correct but too thin to indicate readiness.

**Done when:** Add solution file, git root/branch/head, snapshot ID, readiness, project/document
counts, test-project flag, framework/package counts, and restore status; keep an `includeReadiness`
fast path.

### B4 — Call graph, impact, and Git

#### `CallGraphService.cs` — Modify

**Why (rule 5, 6):** The report sees `maxDepth:0` and empty nodes for unresolved keys; outgoing-only
graph limits real use.

**Done when:** Use `SymbolResolver`; support incoming/outgoing/both, data flow, and interface
implementations; nodes include project/file/line; edges carry evidence; cycles and limits are
honest; unresolved roots return `symbol_not_found`.

#### `ChangeImpactService.cs` — Modify

**Why (rule 4, 5, 6):** `ToImpact(Location)` uses the file path as a symbol key
(`:169-183`), collapsing dedupe and transitive resolution.

**Done when:** Reference/caller impacts resolve to the enclosing caller symbol; diff mode returns
changed symbols/unmapped files; categories include references, implementations, overrides, callers,
endpoints, entities, and tests; dedupe by key + relationship; bounded depth/limit.

#### `GitDiffService.cs` — Modify

**Why (rule 4, 10):** It misses worktrees (`.git` file), nested roots, and untracked files
(`:25,29`).

**Done when:** Use `git rev-parse --show-toplevel`; support `.git` files; include untracked files by
default; validate `baseRevision`; distinguish not-a-repo/git-missing/invalid-revision/clean-tree;
never fetch or mutate.

### B5 — ASP.NET Core and EF

#### `EndpointCatalogService.cs` — Modify (created in Plan A)

**Why (rule 4, 5):** Plan A merged route/auth capabilities, but the catalog still needs semantic
accuracy.

**Done when:** Scan real controllers only (`[ApiController]`, `ControllerBase`/`Controller`, or
`*Controller`); support `[controller]`/`[action]`/`[area]`/conventional/minimal-API routes; merge
controller/base/method auth, policies, roles; filter/group/page; mark evidence.

#### `ServiceRegistrationService.cs` — Modify

**Why (rule 4, 5):** It matches any `AddScoped` invocation and resolves by simple name (`:28-31`,
`:167-180`), causing contradictory results.

**Done when:** Verify an `IServiceCollection` receiver; support generic/typeof/factory/TryAdd/
AddKeyed/AddHttpClient forms; return fully qualified types, project, lifetime, registration kind,
factory hint, and constructor dependencies; resolve via `SymbolResolver` and report ambiguity.

#### `DbContextModelService.cs` — Modify

**Why (rule 4, 5):** It only sees an exact `DbSet` property name (`:43-45`), never table mappings
(`:52`), and operations are method-name-only (`:91-124`).

**Done when:** Recognize `DbContext` by base type; discover `DbSet<T>`, `IDbSet<T>`, `Set<T>()`;
read `[Table]`/`ToTable`/schema/column/key/owned mappings when static; require EF semantic receivers
for operations; ignore `List<T>.Add` and tests by default; classify and pair commits; return
method/type/project/entity/evidence.

#### `EndpointTraceService.cs` — Modify

**Why (rule 5):** It stops at the handler, uses simple type names (`:72`), and scopes DB by file
(`:130`).

**Done when:** Endpoint → controller/action → handler → constructor/method services →
implementations → repositories → DbContext/entity → DB operations; resolve full type identities;
include method-level DI, auth, request/response types; map entities to tables via the snapshot
model; dedupe nodes; bound nodes/edges/depth; return candidates for unmatched routes; label
inference and unknown mappings.

### B6 — Diagnostics, configuration, and exceptions

#### `TestDiscoveryService.cs` — Modify

**Why (rule 9, 10):** Name-only test matching (`:45-48`) creates false positives; diagnostics produce
thousands of infrastructure rows.

**Done when:** `GetDiagnosticsAsync` splits infrastructure vs user diagnostics, dedupes, summarizes,
supports `includeWarnings`/limit/offset/next-token, and never returns the native-reference wall.
Test discovery uses semantic references first, syntax matches last, and always labels related tests
as not guaranteed coverage.

#### `ConfigurationUsageService.cs` — Modify

**Why (rule 4, 5):** Every element access becomes a config key (`:58-75`).

**Done when:** Match only semantic `IConfiguration`/`IConfigurationSection`/`IOptions*` receivers;
keep literal keys; warn on computed keys; return key/kind/consuming type/project/options
type/property/location; exclude values; filter/project/paging.

#### `ExceptionFlowService.cs` — Modify

**Why (rule 4, 8, 10):** It is the strongest tool but unbounded and has no project/file/method
filters.

**Done when:** Add filters, `includeCatchAll`, paging, grouping, containing method/type, and
truncation; keep middleware/handler mappings; do not invent propagation paths.

### B7 — Tests, live validation, and docs

#### `tests/AgentSession.MCP.SourceCodeAnalysis.Tests/` — Add/modify

**Why (rule 2, 10):** The existing 111 tests pass with unresolved types
(`TestDiscoveryServiceTests.cs:50-60`), so they cannot protect the fix.

**Done when:** Add tests for reference packs/native exclusion/duplicate de-dupe, global usings,
readiness, symbol resolution (doc ID/display/ambiguous/file+line), all-project search, glob text
filter, truncation, worktree/untracked Git, real impact keys, route/auth tokens, semantic DI,
`Set<T>`/`ToTable`, EF vs `List.Add`, config receiver checks, diagnostics summaries, and the 16-tool
manifest.

Add an optional live test gated by `SCA_TARGET_SOLUTION=C:\Git\MIDALoans`; skip by default.

#### `AGENTS.md`, `Requirements/`, `wiki/`, `docs/`, `mcp-tool-tests/` — Modify

**Done when:** Documents describe the 16-tool surface, status semantics, symbol-key formats, paging,
and the retained read-only limits. Add a reproducible live smoke checklist for the next review.

## Ordered steps

1. B1 project model + reference resolver + global usings + workspace rebuild.
2. B1 readiness + symbol index/resolver + warmup truthfulness.
3. **Gate B1:** live `LoanModuleDM` has no `CS0009`/`CS1704`/BCL `CS0246`; symbol search works.
4. B2 status/readiness/DTOs; remove high-confidence empty results.
5. B3 navigation/search/source/overview.
6. **Gate B3:** report probes for `LoanModuleFunctionalities`, `DbContext`, `*.cs`, file truncation.
7. B4 call graph/impact/Git.
8. **Gate B4:** graph non-empty; diff surfaces 3 untracked files; impact keys are symbols.
9. B5 routes/auth/DI/DbContext/operations/endpoint trace.
10. **Gate B5:** `ILinkService` resolves; endpoint trace reaches handler + service; EF/config false
    positives gone.
11. B6 diagnostics/config/exception paging.
12. B7 full build/tests/live smoke/docs; complete post-plan evidence.

## Validation

```powershell
dotnet build AgentMcpHelper.slnx --nologo
dotnet test tests/AgentSession.MCP.SourceCodeAnalysis.Tests/AgentSession.MCP.SourceCodeAnalysis.Tests.csproj --nologo
dotnet test tests/AgentSession.MCP.ContractTests/AgentSession.MCP.ContractTests.csproj --nologo
dotnet test tests/AgentSession.MCP.UnitTests/AgentSession.MCP.UnitTests.csproj --nologo
```

Live (`Repository__Id=sca-smoke`, `TargetApp__SolutionRoot=C:\Git\MIDALoans`):

| Tool | Probe | Pass condition |
|---|---|---|
| `get_solution_overview` | no filter | 41 projects; readiness present |
| `code_search` | `LoanModuleFunctionalities` | ≥1 hit with project/file/line |
| `code_symbol` | report display key + doc ID | resolves; no fake unknown shell |
| `search_code_text` | `DbContext`, `*.cs` | ≥1 hit |
| `get_file_content` | 330–340 | correct lines; consistent truncation |
| `get_method_call_graph` | hit from search | nodes/edges non-empty |
| `search_runtime_routes` | `GetAllLoans` | route + auth + controller grouping |
| `trace_endpoint_execution` | `GET api/usecase/GetAllLoansUseCase/GetAllLoans` | handler + service + bounded DB |
| `get_service_registrations` | `ILinkService` | `LinkService` at `Program.cs:119` |
| `resolve_service_implementation` | `ILinkService` | candidate found; no contradiction |
| `get_dbcontext_model` | no filter | contexts/entities present |
| `find_database_operations` | `Installment` | no `Test*` default; honest commits |
| `analyze_change_impact` | `{}` with 3 untracked files | untracked surfaced; impacts keyed by symbols |
| `get_compilation_diagnostics` | `LoanModuleDM` | no CS0009/CS1704; real user diagnostics only |
| `trace_exception_flow` | `BadRequestException` | real sites; paged |
| `find_configuration_usage` | `Connection` | config keys only |

Also test a non-restored project: semantic tools must return `status:"degraded"` with
`PROJECT_NOT_RESTORED`, not empty high confidence.

## Open decisions

1. Approve the offline resolver (reference packs + `project.assets.json` + synthetic global usings).
   Recommended. If Gate B1 cannot reach zero infrastructure diagnostics on the real solution, add
   `MSBuildWorkspace` behind a configuration flag as a fallback, not as a replacement.
2. Approve untracked files by default in `analyze_change_impact`. Recommended; allow
   `includeUntracked:false`.
3. Approve semantic-first/test-syntax-fallback for related tests. Recommended; no test tool returns
   "guaranteed coverage".

## References

- `KnowledgeBase/Plans/source-code-analysis-tool-removal.md` — Plan C (must run first).
- `KnowledgeBase/Plans/source-code-analysis-tool-merge.md` — Plan A (must run before this).
- `KnowledgeBase/Plans/source-code-analysis-remediation.pre-plan-evidence.md` — shared rules,
  reconnaissance, own probe, anti-anchoring notes.
- `KnowledgeBase/Plans/source-code-analysis-defect-fixes.post-plan-evidence.md` — gate results.
- `KnowledgeBase/Plans/source-code-analysis-remediation.working-evidence.md` — resolver and
  surface rationale.
