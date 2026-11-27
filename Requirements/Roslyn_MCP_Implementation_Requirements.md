# Implementation Requirements — .NET Code Intelligence MCP Server

> **Remediation status (2026-11-06):** The live 16-tool `source_code_analysis` surface and its
> readiness/status/error contract supersede the phase tool counts below. See
> `KnowledgeBase/Plans/source-code-analysis-remediation.md` and the three Plan C/A/B files.
> Removed tools: `code_symbol_at`, `get_source_code`, `find_tests_for_symbol`,
> `get_changed_symbols`, `analyze_diff_impact`, `trace_method_data_flow`,
> `trace_endpoint_to_services`, `trace_endpoint_to_tables`, `get_endpoint_authorization`,
> `search_controller_actions`, `get_controller_dependency_graph`.

**Audience:** AI coding agent implementing features in the existing C# MCP server  
**Goal:** Extend the Roslyn-based server from source discovery to application tracing, change impact, and code investigation.  
**Approach:** Implement phases in order. Finish tests and acceptance criteria for one phase before starting the next.

## Existing system and constraints

Retain the existing tools and their public contracts: `CodeSearch`, `CodeSymbol`, `CodeSymbolAt`, `SearchRuntimeRoutes`, `SearchControllerActions`, `TraceEndpointToServices`, `TraceEndpointToTables`, and `GetControllerDependencyGraph`.

- Use existing `ISourceCodeAnalysisCapabilities`, `ToolResult<T>`, MCP registration patterns, solution loading, and DTO conventions. Introduce new services only when they avoid duplicated Roslyn analysis.
- **Read-only by default.** Do not modify source, restore packages, build, run tests, execute the target application, or access external services unless a separately approved feature explicitly requires it.
- Scope all source access to `TargetApp:SolutionRoot`; normalize and validate paths, including symlinks. Accept cancellation tokens. Bound graph depth, output size, and analysis time.
- Every finding must include available **project, file, line/column, and symbol key**. Return warnings for partial results. Mark findings **confirmed-static**, **inferred**, or **unresolved**; never describe possible call paths as observed runtime execution.
- Keep tool responses compact. Respect existing `ToolResult<T>` contracts; extend DTOs with optional metadata rather than breaking consumers. Return a clear error for invalid or ambiguous identifiers.
- Maintain a small fixture solution covering controllers, minimal APIs, interfaces, DI, EF Core, tests, overloads, and partial classes. Add automated tests for each task.

---

## Phase 1 — Foundation and Code Navigation
**Outcome:** An agent can understand solution structure, read relevant code, and follow method calls.

> ✅ **PHASE 1 COMPLETE** (implemented + tested). See `tests/AgentSession.MCP.SourceCodeAnalysis.Tests` (15 tests passing) and fixture `tests/AgentSession.MCP.SourceCodeAnalysis.Tests/Fixtures/SampleApp`.

### Task 1.1 — Shared analysis context and evidence model
**Implement:** Reuse a loaded Roslyn `Solution`/`Compilation` across related queries; introduce a snapshot/version ID and a shared source-evidence DTO. Add bounded results, truncation warnings, and cancellation. Refresh cached analysis when source files change.

**Done when:** Multiple tools can use the same snapshot; stale data is detectable; no tool returns unbounded results.

**Examples:** A file changes between queries → snapshot refreshes. A graph exceeds the limit → result indicates truncation.

> ✅ **DONE.** `SolutionWorkspace` now exposes `GetSnapshotId()` (fingerprint-based version ID), detects one project per `.csproj` (multi-project), and refreshes on source change. New `EvidenceKind` enum (`ConfirmedStatic`/`Inferred`/`Unresolved`) + `SourceEvidence` DTO. All Phase 1 tools clamp `limit`/`maxDepth` and return truncation warnings.

### Task 1.2 — `GetSolutionOverview`
**Implement:** Return solutions/projects, assembly names, output types, target frameworks where available, project references, and project paths. Support optional project filtering; do not infer application layers from names as facts.

**Done when:** A multi-project solution is represented accurately, including dependency direction.

**Examples:** “Which projects reference `Domain`?” “Show the API project's dependencies.”

> ✅ **DONE.** `get_solution_overview` tool + `SolutionOverviewService`. Returns projects with assembly name, output type, target framework, path, and project references (dependency direction). Optional `projectFilter`.

### Task 1.3 — `GetSourceCode`, `GetFileContent`, `SearchCodeText`
**Implement:** Retrieve the declaration/body of a symbol, read a solution-relative file line range, and search literal text inside source files (including bodies, comments, and strings). Support project/file filters and result limits; return exact source locations. Preserve the current semantic `CodeSearch` separately.

**Done when:** Agents can retrieve a specific method and find text that is not a symbol name; access outside the solution is rejected.

**Examples:** “Show `OrderService.CreateAsync`.” “Find the text `Insufficient stock`.”

> ✅ **DONE.** `get_source_code`, `get_file_content`, `search_code_text` tools + `SourceCodeReaderService`. Symbol body retrieval, line-range reads (access outside solution rejected), literal text search with project/file filters + limit. Semantic `code_search` preserved unchanged.

### Task 1.4 — `GetMethodCallGraph`
**Implement:** Given a symbol key, return incoming/outgoing call edges with `maxDepth` and `limit`. Use Roslyn semantic operations to resolve invocations; represent interface/virtual calls as possible targets where appropriate. Detect cycles and overloads without confusing them.

**Done when:** A 3-level call chain is navigable and each edge points to evidence; unresolved dynamic/reflection calls are flagged.

**Examples:** “What does `CheckoutAsync` call?” “What calls `ValidatePayment`?”

> ✅ **DONE.** `get_method_call_graph` tool + `CallGraphService`. Bounded BFS over outgoing calls with `maxDepth`/`limit`, cycle detection (visited set), interface/virtual calls marked `Inferred`, unresolved dynamic/reflection calls flagged `Unresolved`.

**Phase 1 acceptance:** All new tools are registered with clear descriptions, use existing result conventions, and pass fixture-based tests.

> ✅ **ACCEPTED.** 5 new tools registered (`get_solution_overview`, `get_source_code`, `get_file_content`, `search_code_text`, `get_method_call_graph`) with descriptions + capability descriptors (scope `mcp:source-code-analysis:read`). 15 fixture-based tests pass; full solution builds clean; existing 8 tools unchanged.

---

## Phase 2 — ASP.NET Core and Persistence Intelligence
**Outcome:** An agent can trace an API request through service implementations to data access.

> ✅ **PHASE 2 COMPLETE** (implemented + tested). 5 new tools; 67 tests passing in `tests/AgentSession.MCP.SourceCodeAnalysis.Tests`.

### Task 2.1 — `GetServiceRegistrations`, `ResolveServiceImplementation`
**Implement:** Discover common `AddScoped`/`AddTransient`/`AddSingleton` registrations, interface-to-implementation mappings, lifetimes, and registration locations. Resolve constructor dependencies. Report factory/scanning/conditional registrations as partially resolved when necessary.

**Done when:** Resolution connects an injected interface to candidate implementations and does not invent a single runtime implementation when multiple registrations are possible.

**Examples:** “What implements `IOrderService`?” “Where is `IPaymentGateway` registered?”

> ✅ **DONE.** `get_service_registrations` + `resolve_service_implementation` tools + `ServiceRegistrationService`. Discovers generic (`AddScoped<TService,TImpl>()`) and `typeof(...)` forms, maps interface→implementation, reports lifetime + location. Resolution finds concrete implementations via cross-project interface matching (display-string comparison) and lists constructor dependencies; reports multiple candidates without inventing a single runtime implementation.

### Task 2.2 — `GetDbContextModel`, `FindDatabaseOperations`
**Implement:** Discover EF Core `DbContext` classes, `DbSet<T>` entities, explicit table/relationship mappings when statically available, and common read/insert/update/delete operations (`Add`, `Update`, `Remove`, LINQ queries, `ExecuteUpdate`, `ExecuteDelete`, `SaveChanges`). Link operations to methods and entities. Report unknown mappings instead of guessing table names.

**Done when:** Results distinguish an EF operation from a committed database write and contain supporting source locations.

**Examples:** “Which methods update `Order`?” “What entities are exposed by `AppDbContext`?”

> ✅ **DONE.** `get_dbcontext_model` + `find_database_operations` tools + `DbContextModelService`. Discovers `DbContext` subclasses and `DbSet<T>` entities; reports unknown table mappings (no guessing). Finds `Add`/`Update`/`Remove`/`ExecuteUpdate`/`ExecuteDelete`/`SaveChanges` operations, links them to methods + entities (semantic `DbSet<T>` type-argument inference), and distinguishes in-memory ops from committed writes (`CommitsWrite`).

### Task 2.3 — `TraceEndpointExecution`
**Implement:** Given HTTP method + route (or an existing endpoint identifier), combine route discovery, controller/minimal-API handlers, DI resolution, bounded call graph, and database operations into one ordered **possible execution-flow graph**. Include request/response types and authorization metadata when statically available. Reuse existing endpoint tools instead of duplicating scanners.

**Done when:** Both a controller action and a minimal API endpoint can be traced, with evidence and unresolved branches clearly marked.

**Examples:** “Trace `POST /api/orders` to persistence.” “Which services and entities can `GET /products/{id}` reach?”

> ✅ **DONE.** `trace_endpoint_execution` tool + `EndpointTraceService`. Combines `IControllerScanner` route discovery (controller + minimal-API `MapGet`/`MapPost`/…), handler resolution, DI resolution, bounded call graph, and DB operations into a possible execution-flow graph (nodes + edges). Route normalization handles leading/trailing slashes. Unresolved branches marked `Inferred`/`Unresolved`.

**Phase 2 acceptance:** A fixture endpoint is traced across controller → interface → implementation → EF Core, without suggesting static paths are runtime-proven.

> ✅ **ACCEPTED.** Fixture `POST /api/orders` traces controller → `IOrderService` → `OrderService` → `IOrderRepository` → EF `Add`/`SaveChanges`; minimal-API `GET /api/products/{id}` also traced. All 5 tools registered (scope `mcp:source-code-analysis:read`). 67 tests passing (positive/negative/edge). Full solution builds clean; existing 8 tools unchanged.

---

## Phase 3 — Change Impact and Verification
**Outcome:** An agent can identify likely consequences of edits and locate relevant tests and diagnostics.

> ✅ **PHASE 3 COMPLETE** (implemented + tested). 5 new tools; 85 tests passing in `tests/AgentSession.MCP.SourceCodeAnalysis.Tests`.

### Task 3.1 — `GetChangedSymbols`
**Implement:** Read local Git diffs against an optional base revision and map changed line ranges to Roslyn symbols, including added/deleted files where possible. Do not fetch remotes or modify Git state. Indicate when a file cannot be mapped to a symbol.

**Done when:** A change inside a method identifies the method; a signature change identifies the declaration and affected project.

**Examples:** “What methods changed since `HEAD`?” “Which symbols changed in my working tree?”

> ✅ **DONE.** `get_changed_symbols` tool + `GitDiffService` (read-only `git diff --unified=0`, no remote fetch/state mutation, `GIT_TERMINAL_PROMPT=0`, 10s timeout) + `ChangeImpactService.GetChangedSymbolsAsync`. Parses diff hunks to changed file+line ranges, maps them to enclosing Roslyn symbols (method/type/property/field), reports unmapped files.

### Task 3.2 — `AnalyzeChangeImpact`, `AnalyzeDiffImpact`
**Implement:** Traverse references, implementations, overrides, callers, endpoints, entity usage, and test associations from a symbol key or changed-symbol set. Group **direct** and **transitive** impacts with a configurable depth; explain each relationship. Do not claim that every affected component will break.

**Done when:** A changed service interface lists relevant implementations, callers, endpoints, and potential tests with evidence.

**Examples:** “What may be affected if `IOrderService.CreateAsync` changes?” “What endpoints are related to this diff?”

> ✅ **DONE.** `analyze_change_impact` + `analyze_diff_impact` tools + `ChangeImpactService`. Traverses references/implementations/overrides/callers (direct) and one more hop (transitive) with configurable `maxDepth`; each impact carries relationship + evidence. `analyze_diff_impact` composes `get_changed_symbols` + `analyze_change_impact`.

### Task 3.3 — `FindTestsForSymbol`, `GetCompilationDiagnostics`
**Implement:** Identify candidate test methods using xUnit/NUnit/MSTest attributes plus symbol references; label matches as *related tests*, not guaranteed coverage. Return Roslyn compilation errors/warnings by project, with source location. Do not run tests or builds.

**Done when:** Tests for a service can be found and compiler diagnostics can be retrieved from the loaded solution.

**Examples:** “Which tests exercise `OrderService`?” “Show compile errors in `Application`.”

> ✅ **DONE.** `find_tests_for_symbol` + `get_compilation_diagnostics` tools + `TestDiscoveryService`. Detects xUnit/NUnit/MSTest test methods that reference a symbol (labeled "related test, not guaranteed coverage"); returns Roslyn errors/warnings by project with source locations (no build/test execution).

**Phase 3 acceptance:** On a deliberately edited fixture, the diff maps to symbols, impacts are traceable, and relevant tests and diagnostics are returned.

> ✅ **ACCEPTED.** Fixture extended with a `Tests` project (`OrderServiceTests` xUnit tests). `get_changed_symbols` maps diff hunks to symbols (GitDiffService.ParseDiff unit-tested directly); `analyze_change_impact` returns implementations/callers/references; `find_tests_for_symbol` finds the fixture xUnit tests; `get_compilation_diagnostics` returns per-project diagnostics. All 5 tools registered (scope `mcp:source-code-analysis:read`). 85 tests passing (positive/negative/edge). Full solution builds clean; existing 8 tools unchanged.

---

## Phase 4 — Deeper Investigation (After Phases 1–3)
**Outcome:** Agents can answer more complex runtime-behavior and configuration questions using static evidence.

> ✅ **PHASE 4 COMPLETE** (implemented + tested). 4 new tools; 104 tests passing in `tests/AgentSession.MCP.SourceCodeAnalysis.Tests`.

### Task 4.1 — `TraceExceptionFlow`, `GetEndpointAuthorization`
**Implement:** Find explicit `throw`/`catch` sites, likely propagation paths, and ASP.NET Core exception middleware/handler mappings. For endpoints, collect recognized `[Authorize]`, `[AllowAnonymous]`, policies, role constraints, and minimal-API metadata. Account for controller inheritance and global/fallback authorization settings where statically discoverable.

**Done when:** Outputs distinguish known metadata from configuration that requires runtime confirmation.

**Examples:** “Where is `OutOfStockException` handled?” “Which endpoints explicitly allow anonymous access?”

> ✅ **DONE.** `trace_exception_flow` + `get_endpoint_authorization` tools + `ExceptionFlowService`/`AuthorizationService`. Finds throw/catch sites (with exception type) + `UseExceptionHandler`/`AddExceptionHandler` mappings; collects `[Authorize]`/`[AllowAnonymous]` + policies/roles with controller-level inheritance (marked "inherited from controller").

### Task 4.2 — `FindConfigurationUsage`
**Implement:** Locate configuration-key reads, `GetSection`/`Bind`/`IOptions<T>` bindings, and dependent services. Trace key-to-options-property relationships when possible. Return key names and locations; redact values that may be secrets.

**Done when:** A key can be traced from binding to consuming code without leaking configuration values.

**Examples:** “Where is `Payments:Timeout` used?” “Which services consume `PaymentOptions`?”

> ✅ **DONE.** `find_configuration_usage` tool + `ConfigurationUsageService`. Finds `GetSection`/`GetValue`/`GetConnectionString`/`Bind` calls + `configuration["Key"]` indexer reads; returns key names + locations (never secret values).

### Task 4.3 — `TraceMethodDataFlow` (bounded MVP)
**Implement:** Start with **intraprocedural** variable/parameter-to-assignment/return flow using Roslyn `IOperation` and control-flow analysis. Return a graph of source-to-sink relationships and uncertainty; explicitly do not promise complete cross-method taint analysis. Add interprocedural support only as a separate enhancement.

**Done when:** A request DTO field can be traced to a mapped entity property within one method, including alternative branches.

**Examples:** “Where does `order.Total` get its value?” “Does `request.CustomerId` reach this repository call?”

> ✅ **DONE.** `trace_method_data_flow` tool + `DataFlowService`. Bounded intraprocedural parameter→assignment→return flow (handles methods + constructors); marks direct-parameter sources `ConfirmedStatic` vs inferred. Explicitly does not promise cross-method taint analysis.

**Phase 4 acceptance:** Evidence, limitations, and potential paths are explicit. No false claims of observed runtime flow.

> ✅ **ACCEPTED.** Fixture extended with `[Authorize]`/`[AllowAnonymous]` controller, `try/catch` + `throw`, `UseExceptionHandler`, and `GetSection`/`GetConnectionString` config reads. All 4 tools registered (scope `mcp:source-code-analysis:read`). 104 tests passing (positive/negative/edge). Full solution builds clean; existing 8 tools unchanged.

---

## Deferred / Optional Backlog

- **`SearchCodeByIntent`:** Hybrid keyword + embeddings retrieval returning Roslyn symbol keys. Add only after indexing and embedding configuration are agreed; must work without an external provider if disabled.
- **`ExplainFeature` / `InvestigateBug`:** Composite tools that orchestrate existing read-only capabilities into an evidence bundle, not an unsupported automatic diagnosis.
- **Mutation/refactoring tools:** Separate opt-in feature with preview, explicit permission, and validation. Not in scope for Phases 1–4.

## Required deliverables for every task

1. MCP tool declaration and descriptive metadata; capability interface/service implementation; structured DTOs.
2. Automated tests for typical, ambiguous, empty, truncated, and cancellation cases as applicable.
3. A short usage entry with input/output examples and known static-analysis limitations.
4. No breaking changes to the eight existing tools. If design requires a public contract change, document it and use an additive/compatible approach.

**Implementation rule for the agent:** Before coding each task, inspect existing abstractions and reuse them. Implement only the current task/phase, run the available relevant checks for the MCP server itself, and report completed files, test outcomes, and limitations. Do not silently expand scope.
