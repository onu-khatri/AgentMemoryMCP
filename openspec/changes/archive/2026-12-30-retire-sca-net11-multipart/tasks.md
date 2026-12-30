## 1. Retire SourceCodeAnalysis — delete trees and live build references

- [x] 1.1 Delete `src/Hosts/AgentSession.MCP.SourceCodeAnalysisHost/`, `src/Modules/SourceCodeAnalysis/` (module + `.Contracts`), `tests/AgentSession.MCP.SourceCodeAnalysis.Tests/`, `benchmarks/AgentSession.MCP.SourceCodeAnalysis.Benchmarks/`, and `installer/docs/hosts/source-code-analysis.md`; verify the folders no longer exist with `Test-Path` and no remaining file under those paths is tracked.
- [x] 1.2 Remove the SourceCodeAnalysis project entries from `AgentMcpHelper.slnx` (lines 13, 29-32, 41, 48); verify `Select-String -Path AgentMcpHelper.slnx -Pattern 'SourceCodeAnalysis'` returns no matches.
- [x] 1.3 Remove the SourceCodeAnalysis entries from `tests/AgentSession.MCP.ArchitectureTests/ArchitecturePolicy.cs` (enum member line 12, expected projects lines 28/39-41, allowed references 74-76, package set 176-179, role mapping 255, package-owner clause 287, classify branch 371); verify no `SourceCodeAnalysis` match remains in the file and `dotnet test tests/AgentSession.MCP.ArchitectureTests/AgentSession.MCP.ArchitectureTests.csproj --nologo` reports no `SOLUTION_INVENTORY_MISSING` or `SOLUTION_INVENTORY_UNEXPECTED` from these entries.
- [x] 1.4 Remove SourceCodeAnalysis launch/task entries from `.vscode/launch.json` (79-116, compound list line 144) and `.vscode/tasks.json` (128-147); verify both files parse as valid JSON and contain no `SourceCodeAnalysis` match.
- [x] 1.5 Remove the `source-code-analysis` host entry from `installer/hosts.json` (36-45), its 6 aliases from `installer/lib/hosts.js` (20-25), and update `installer/test/hosts.test.js` (11-19, 40) to the remaining 4-host list and alias expectations; verify `node --test test/*.js` in `installer/` passes.
- [x] 1.6 Remove the `onu_source_code_analysis` client config block from `installer/docs/MCP-CLIENT-CONFIG.md` (66-73) and the `source-code-analysis` host id from `installer/README.md` (44); verify no `source-code-analysis` reference remains in installer docs except intentionally removed.
- [x] 1.7 Remove the `Microsoft.CodeAnalysis.CSharp.Workspaces` version from `Directory.Packages.props` (line 8) after confirming no surviving csproj references it (`Select-String -Path (Get-ChildItem -Recurse -Filter *.csproj)`); verify `Select-String` returns no consuming csproj and the solution restores.

## 2. Retire SourceCodeAnalysis — agent instructions and documentation

- [x] 2.1 Remove the SourceCodeAnalysis MCP section from `AGENTS.md` (lines 3-32), leaving only a minimal repository-instructions header; verify the remaining file contains no tool names from the retired server (`code_search`, `get_solution_overview`, `trace_endpoint_execution`, etc.).
- [x] 2.2 Delete SourceCodeAnalysis-only docs (`docs/architecture/source-code-analysis-*.md`, `Requirements/Roslyn_MCP_Implementation_Requirements.md`, root `sca-full.txt`, `mcp-tool-tests/source_code_analysis-2026-11-05/*`, `KnowledgeBase/Plans/source-code-analysis-*.md`); verify those paths no longer exist.
- [x] 2.3 Remove only SourceCodeAnalysis content from mixed files: `docs/architecture/roslyn-cold-start-optimization.md`, `wiki/AspNetIntelligence/README.md` (line 18), `mcp-tool-tests/aspnet_intel-2026-11-05/findings.md` (line 12), `mcp-tool-tests/r2-testing/aspnet_intel-2026-11-05-r2/requests-responses.md` (line 6); verify unrelated content remains and a repo-wide `SourceCodeAnalysis|source-code-analysis` search (excluding `bin/`, `obj/`, `.tmp/`, `.worktrees/`, `openspec/`) returns no live references.

## 3. Migrate the project to .NET SDK 11.0.101

- [x] 3.1 Update `global.json` to SDK `11.0.101` (keep `rollForward: latestPatch`, `allowPrerelease: false`); verify `dotnet --version` inside the repo reports `11.0.101`.
- [x] 3.2 Change `Directory.Build.props` `TargetFramework` from `net10.0` to `net11.0`, and update the hard-coded `net10.0` worker/host output paths in `tests/AgentSession.MCP.IntegrationTests/AgentSession.MCP.IntegrationTests.csproj` (lines 36-37) to `net11.0`; verify no `net10.0` remains in tracked csproj/props.
- [x] 3.3 Restore, build, and test on SDK 11.0.101 (`dotnet build AgentMcpHelper.slnx --nologo`, then each test project); bump a `Directory.Packages.props` version only where the net11.0 build/test fails from that package, and record each bump and its reason in the change evidence.

## 4. ExecuteApi contracts and DTOs

- [x] 4.1 Add `ApiRequestPartDto`, `ApiResponseFileDto`, and `ApiResponsePartDto` under `AgentSession.MCP.AspNetIntelligence.Contracts/Testing/`; verify the Contracts project builds.
- [x] 4.2 Extend `ApiExecutionResultDto` with additive response fields (`ResponseContentType`, `ResponseKind`, `ResponseFiles`, `ResponseParts`, `ResponseBodyBase64`) appended with defaults, keeping existing fields and order; verify existing positional construction and `MergedCapabilitiesTests` compile unchanged.
- [x] 4.3 Extend `IAspNetIntelligenceTestingCapabilities.ExecuteApi` with optional `string? bodyContentType = null` and `IReadOnlyList<ApiRequestPartDto>? parts = null` before `CancellationToken`, and update the interface implementation and tool call sites; verify the solution builds and `ServiceRegistrationTests` still resolves the capability.

## 5. ExecuteApi request building (multipart and form)

- [x] 5.1 Build request content from parts and `bodyContentType` in `AspNetIntelligenceTestingCapabilities.ExecuteApi` (multipart/form-data with boundary and file parts; form-urlencoded for non-file parts), keeping the JSON string `body` default path and never attaching content for GET; verify with stub-handler tests that assert the outgoing content type, boundary, part names, and file name/content type.
- [x] 5.2 Resolve and report request `ContentType` and `HasBody` for preview and execution (including the multipart/form content types), keeping the existing `ContentType == "application/json"` assertion valid; verify merged capability tests pass.
- [x] 5.3 Verify policy is unchanged for multipart/form requests: GET sends no body, DELETE is forbidden, and multipart POST/PUT/PATCH require `Sql:TestDatabaseConfirmed=true`; verify tests assert `test_database_not_confirmed` when unconfirmed and `forbidden_by_policy` for DELETE.

## 6. ExecuteApi response classification and file output

- [x] 6.1 Add `ResponseOutputDirectory` to `McpServerOptions`; verify it binds from the `McpServer` section.
- [x] 6.2 Read the response as bytes bounded by `ResponseMaxBytes` and classify into `json`, `text`, `data`, `multipart`, `files`, or `stream` per the design precedence, setting `ResponseContentType` and `ResponseKind`; verify stub-handler tests cover each kind.
- [x] 6.3 Return `json`/`text` bodies inline via `Body` and write `data`/`multipart`/`files`/`stream` payloads to files in `ResponseOutputDirectory` with the correct extension; populate `ResponseFiles`/`ResponseParts` metadata and preserve the `Truncated` flag; verify tests assert written bytes, extension, and metadata.
- [x] 6.4 When `ResponseOutputDirectory` is blank and a response needs file output, return `not_configured` and write nothing; verify a test asserts the error code and that no file was created.
- [x] 6.5 Update the `execute_api` tool description in `AspNetIntelligenceTools.Testing.cs` to document the new body/parts and response-kind behavior; verify the tool signature exposes the new optional parameters.

## 7. Verification

- [x] 7.1 Run the canonical verification commands and record results: `dotnet build AgentMcpHelper.slnx --nologo`; `dotnet test tests/AgentSession.MCP.AspNetIntelligence.Tests/AgentSession.MCP.AspNetIntelligence.Tests.csproj --nologo`; `dotnet test tests/AgentSession.MCP.ArchitectureTests/AgentSession.MCP.ArchitectureTests.csproj --nologo`; `node --test test/*.js` in `installer/`; verify no new failures beyond the pre-existing baseline were introduced by this change.
