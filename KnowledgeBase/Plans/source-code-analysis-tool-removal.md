---
kind: implementation-plan
status: Implemented
scope: tool-removal
change: source-code-analysis-tool-removal
task: remove-source-code-analysis-low-value-tools
created_at: 2026-11-06
plan_version: 1
approved_by: user
approved_at: 2026-11-06
implemented_at: 2026-11-06
sequence: 1
---

# Plan C — Remove low-value `source_code_analysis` tools (27 → 24)

## Goal

Remove the three tools that provide no trustworthy capability and create false confidence, before
merging the remaining duplicates.

**Surface after this plan: 24 tools.**

Removed with no direct replacement:

- `get_controller_dependency_graph` — every controller reports the same empty/imprecise
  repositories/entities/tables, and mapper files are emitted as controllers
  (`mcp-tool-tests/source_code_analysis-2026-11-05/findings.md:79,162,173`;
  `DependencyScanner.cs:63-77`).
- `get_endpoint_authorization` — duplicate of route discovery for generated routes, false-negative
  for hand-written controllers such as `CacheController`
  (`findings.md:66,174`; `AuthorizationService.cs:17-75`).
- `find_tests_for_symbol` — always `tests:[]` with a resolution warning; test association moves into
  `code_symbol` in Plan A (`findings.md:74,175`; `TestDiscoveryService.cs:20-75`).

Plan C is deliberately mechanical. It changes the exposed surface and descriptors only; the
semantic fixes are in Plan B. When a removed capability is preserved, the replacement is stated so
the temporary loss is explicit.

## Changes

### `src/Hosts/AgentSession.MCP.SourceCodeAnalysisHost/SourceCodeAnalysisToolNames.cs` — Modify

**Why (rule 6):** Remove the three tool names from the public surface.

**Contract impact:** Three operations disappear; callers receive an unknown-tool error until they
migrate.

**Done when:** Constants `GetControllerDependencyGraph`, `GetEndpointAuthorization`, and
`FindTestsForSymbol` are deleted; no other tool name changes.

### `src/Hosts/AgentSession.MCP.SourceCodeAnalysisHost/SourceCodeAnalysisTools.cs` — Modify

**Why (rule 6):** Remove the three MCP methods and their descriptions.

**Contract impact:** Surface drops from 27 to 24.

**Done when:** The three `[McpServerTool]` methods are deleted; the remaining 24 methods keep their
names and current signatures (Plan A changes signatures).

### `src/Modules/SourceCodeAnalysis/AgentSession.MCP.SourceCodeAnalysis.Contracts/Capabilities/ISourceCodeAnalysisCapabilities.cs` — Modify

**Why (rule 6):** The capability contract must not expose deleted operations.

**Done when:** `GetControllerDependencyGraph`, `GetEndpointAuthorization`, and `FindTestsForSymbol`
are removed from the interface.

### `src/Modules/SourceCodeAnalysis/AgentSession.MCP.SourceCodeAnalysis/Capabilities/SourceCodeAnalysisCapabilities.cs` — Modify

**Why (rule 6):** Delete the capability implementations so no host can call a removed tool.

**Done when:** The three methods and audit calls are deleted; no dead `_audit.ToolInvoked` entries
remain for removed tools.

### `src/Hosts/AgentSession.MCP.SourceCodeAnalysisHost/SourceCodeAnalysisModuleRegistrationDescriptor.cs` — Modify

**Why (rule 6):** The descriptor is the host capability manifest; 27 entries would disagree with the
24-tool surface.

**Done when:** The three `Capability(...)` entries are removed; the descriptor and tool reflection
surface both report 24.

### `src/Modules/SourceCodeAnalysis/AgentSession.MCP.SourceCodeAnalysis/Catalog/DependencyScanner.cs` — Leave for Plan A

**Why:** `DependencyScanner` still backs `trace_endpoint_to_services` and
`trace_endpoint_to_tables` until Plan A merges them. Do not delete it in Plan C.

**Done when:** `GetControllerDependencyGraph` is unused by the tool surface but the two remaining
trace methods still compile.

### `tests/AgentSession.MCP.SourceCodeAnalysis.Tests/SourceCodeAnalysisManifestTests.cs` — Modify

**Why (rule 6):** The manifest test currently asserts 27
(`SourceCodeAnalysisManifestTests.cs:21,44`) and must track each plan.

**Done when:** Assert exactly **24** tools and **24** capabilities after Plan C; assert
`get_controller_dependency_graph`, `get_endpoint_authorization`, and `find_tests_for_symbol` are
absent; assert all remaining tools still have descriptions.

### `AGENTS.md`, `wiki/`, `docs/` — Modify

**Why (rule 1, 6):** Agents use these documents as instructions; stale tool names cause failed
calls and negative reviews.

**Done when:** The three removed tools are deleted from instructions. Add a short migration note:
- `get_controller_dependency_graph` → use `trace_endpoint_execution` after Plan A.
- `get_endpoint_authorization` → use `search_runtime_routes` after Plan A.
- `find_tests_for_symbol` → use `code_symbol(includeTests: true)` after Plan A.

## Ordered steps

1. Remove the three names from `SourceCodeAnalysisToolNames`.
2. Remove the three tools from `SourceCodeAnalysisTools`.
3. Remove the three methods from the interface and capability implementation.
4. Remove the three descriptor entries.
5. Update the manifest test to 24 and the three absence assertions.
6. Update AGENTS/wiki/docs migration note.
7. Build and run the SourceCodeAnalysis test project.
8. Record the result in the post-plan evidence file.

**Completion condition for step 8:** manifest 24/24, build 0 errors, no removed tool name remains in
the host surface or descriptor. (Remaining `DependencyScanner` service methods are allowed.)

## Validation

```powershell
dotnet build AgentMcpHelper.slnx --nologo
dotnet test tests/AgentSession.MCP.SourceCodeAnalysis.Tests/AgentSession.MCP.SourceCodeAnalysis.Tests.csproj --nologo
```

Expected:

- Build 0 errors.
- SourceCodeAnalysis tests pass after the manifest expectation changes.
- Reflection over `SourceCodeAnalysisTools` returns exactly 24 `[McpServerTool]` methods.
- `SourceCodeAnalysisModuleRegistrationDescriptor.Value.Capabilities.Count == 24`.
- No `get_controller_dependency_graph`, `get_endpoint_authorization`, or `find_tests_for_symbol`
  appears in tool names, descriptor, AGENTS, or wiki.

## Open decisions

- None for the removal itself. The replacement behavior for endpoint authorization and tests is
  implemented in Plan A; if those replacements are rejected, do not remove those two tools.

## References

- `KnowledgeBase/Plans/source-code-analysis-remediation.pre-plan-evidence.md` — shared rules,
  reconnaissance, and own-review findings.
- `KnowledgeBase/Plans/source-code-analysis-tool-removal.post-plan-evidence.md` — execution record;
  fill after steps 1–8.
- `KnowledgeBase/Plans/source-code-analysis-remediation.working-evidence.md` — why the 16-tool
  target and the removal/merge split were chosen.
