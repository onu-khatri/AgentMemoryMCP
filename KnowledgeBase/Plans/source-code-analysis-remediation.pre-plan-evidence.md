# Pre-plan evidence — source_code_analysis remediation

## 1. Rule inventory

| # | Rule | Authority |
|---|---|---|
| 1 | Prefer SourceCodeAnalysis MCP tools for structural code questions instead of raw filesystem tools. | `AGENTS.md:3-18` |
| 2 | Analysis is read-only by default; do not restore, build, run tests, or execute the target app. | `Requirements/Roslyn_MCP_Implementation_Requirements.md:12-13` |
| 3 | Keep all source access scoped and path-validated under `TargetApp:SolutionRoot`; accept cancellation and bound output. | `Requirements/Roslyn_MCP_Implementation_Requirements.md:13` |
| 4 | Every finding must include project, file, line/column, and symbol key where available. | `Requirements/Roslyn_MCP_Implementation_Requirements.md:14` |
| 5 | Return warnings for partial results and mark findings confirmed-static, inferred, or unresolved; never present static paths as runtime execution. | `Requirements/Roslyn_MCP_Implementation_Requirements.md:14` |
| 6 | Keep responses compact; extend DTOs with optional metadata instead of breaking consumers; return clear errors for invalid or ambiguous identifiers. | `Requirements/Roslyn_MCP_Implementation_Requirements.md:15` |
| 7 | Reuse the loaded Roslyn solution/compilation; refresh when source changes. | `Requirements/Roslyn_MCP_Implementation_Requirements.md:25-32` |
| 8 | Surface truncation, not silently drop data. | `Requirements/Roslyn_MCP_Implementation_Requirements.md:26` |
| 9 | Treat tests as related tests, not guaranteed coverage. | `Requirements/Roslyn_MCP_Implementation_Requirements.md:129-135` |
| 10 | Provider must diagnose and report degraded analysis honestly. | user request; `mcp-tool-tests/source_code_analysis-2026-11-05/findings.md:17-18,85-86,94-103` |

## 2. Seed → question → evidence log

| Seed | Question | Search / observation | Opened evidence |
|---|---|---|---|
| Report root cause | Why do all symbol tools return empty? | Read the report and the workspace loader | `findings.md:19-48`; `SolutionWorkspace.cs:329-353` |
| Report says 26 tools | Is the manifest really 26? | Counted tool names, descriptor, tests | `SourceCodeAnalysisToolNames.cs:5-39` (27 names); `SourceCodeAnalysisManifestTests.cs:21,44` (27); `findings.md:3` (26) |
| `code_search` empty | Does search span all projects? | Read `SearchSymbolsAsync` | `CodeSearchService.cs:22-24` uses `solution.Projects.FirstOrDefault()` |
| `search_code_text` empty with `*.cs` | How is `fileFilter` applied? | Read the search loop | `SourceCodeReaderService.cs:65` uses `file.Contains(fileFilter)` |
| BCL types missing | Are implicit usings/generated files loaded? | Read source enumeration and exclusion | `SolutionWorkspace.cs:306-327` only `*.cs` and excludes all `/obj/` |
| Duplicate references | Why CS1704 in our own probe? | Read reference builder | `SolutionWorkspace.cs:339-351` adds host `AppDomain` assemblies |
| Truncation mismatch | Why inner true / envelope false? | Read reader and capability | `SourceCodeReaderService.cs:160`; `SourceCodeAnalysisCapabilities.cs:111-113` |
| Code symbol at no `data` | Why is `data` omitted? | Read tool/capability/result | `SourceCodeAnalysisTools.cs:25-29`; `SourceCodeAnalysisCapabilities.cs:46-51`; `ToolResult.cs:5` (nullable `Data`) |
| Change impact empty/wrong | Are reference impacts symbols? | Read impact conversion | `ChangeImpactService.cs:169-183` uses file path as `SymbolKey` |
| Git wrong | Does it detect worktrees/untracked? | Read git service | `GitDiffService.cs:25` checks only `.git` directory; `:29` runs only `git diff` |
| Controller false positives | How are controllers discovered? | Read dependency scanner | `DependencyScanner.cs:63-77` emits every `*.cs` as a controller |
| Endpoint trace shallow | How are service types propagated? | Read trace service | `EndpointTraceService.cs:72` uses `param.Type.Name`; `:130` filters DB ops by file only |
| EF false positives | Does it verify EF receivers? | Read DB operations | `DbContextModelService.cs:91-124` matches method names only |
| Config false positives | Does it verify `IConfiguration` receivers? | Read config service | `ConfigurationUsageService.cs:58-75` matches every element access |
| Confidence | Where is high confidence set? | Read result factory | `ToolResult.cs:11` default `high`; capabilities call `Ok` without status/confidence (`SourceCodeAnalysisCapabilities.cs:36,50`) |
| Test blind spot | Do tests require resolved symbols? | Read diagnostics test | `TestDiscoveryServiceTests.cs:50-60` explicitly accepts broken references |

## 3. Own live probe (this repository)

Command: start `AgentSession.MCP.SourceCodeAnalysisHost` Debug with `Repository__Id=probe`, `TargetApp__SolutionRoot=D:\RND\ONU\AgentMemoryMCP`.

Observed:

```text
code_search("SolutionWorkspace", kind=class) -> 0, warnings=[], confidence=high
search_code_text("class SolutionWorkspace", fileFilter="*.cs") -> 0, warnings=[], confidence=high
get_compilation_diagnostics(projectFilter="AgentSession.MCP.SourceCodeAnalysis")
  -> 2112 diagnostics; first CS1704 duplicate assembly
     AgentSession.MCP.SourceCodeAnalysis.Contracts
```

This confirms the report's false-empty class and adds two findings it did not name:

1. `code_search` only searches the first project, so a type in a later project is invisible.
2. `fileFilter` is a substring, not a glob; `*.cs` can never match a file path.
3. Host `AppDomain` assemblies create duplicate-reference errors (`CS1704`) in addition to native `CS0009`.

Current test baseline: `dotnet test tests/AgentSession.MCP.SourceCodeAnalysis.Tests` → **111 passed**, despite these defects. The tests are mostly syntax/shape assertions and do not gate on resolved symbols or zero diagnostics.

## 4. Current-state notes

- Tool surface is **27**, not the report's **26**. The report omits `get_source_code`.
- `ToolResult<T>` already has `Warnings`, `Confidence`, `Truncated`, `NextPageToken`, and `Error`, but no explicit status/readiness field (`ToolResult.cs:5-27`).
- No SourceCodeAnalysis capability uses `ToolResult.Fail` (`SourceCodeAnalysisCapabilities.cs:31-227`).
- The workspace discovers all `*.csproj` under the root, not the projects in a chosen `.sln`/`.slnx` (`SolutionWorkspace.cs:209-242`).
- The persistent index stores project metadata and source files only, keyed by a source-mtime fingerprint (`SolutionIndexStore.cs:26-41`; `SolutionWorkspace.cs:356-366`).
- The semantic services repeatedly call `GetCompilationAsync` and scan all symbols; there is no shared symbol index/resolver.

## 5. Anti-anchoring notes

- Do not treat existing tests as proof of correctness; they pass with unresolved types.
- Do not copy the report's 26-tool count; the implementation is 27.
- Do not keep name-pattern scanners and call them semantic; either build on Roslyn or label them heuristic.
- Do not add a reference pack fix alone; implicit/global usings and generated sources are also missing.
- Do not merge tools merely to hit a number; merge only where one result shape and one user question are genuinely shared.
