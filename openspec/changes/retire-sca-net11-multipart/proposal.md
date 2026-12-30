## Why

The solution still ships a SourceCodeAnalysis MCP host and module that is unused, is referenced across build, architecture policy, installer, and documentation, and currently fails to compile (a stale test project), while `global.json` pins .NET SDK `10.0.401` that is not installed — so the canonical `dotnet build/test` cannot run. At the same time, `TestingCapabilities.ExecuteApi` can only send a JSON body and return a single lossy UTF-8 string, so it cannot exercise multipart/form endpoints or safely return binary, multipart, file, or streamed responses. This change retires the dead SourceCodeAnalysis surface, moves the repository onto the installed .NET SDK `11.0.101`, and extends `execute_api` to build structured multipart/form requests and return every response kind without corrupting content.

## What Changes

The change runs as three ordered steps in a single change: retire → .NET 11 migration → multipart/form support.

1. Retire SourceCodeAnalysis
   - Delete `src/Hosts/AgentSession.MCP.SourceCodeAnalysisHost/`, `src/Modules/SourceCodeAnalysis/` (module + `.Contracts`), `tests/AgentSession.MCP.SourceCodeAnalysis.Tests/`, `benchmarks/AgentSession.MCP.SourceCodeAnalysis.Benchmarks/`, and `installer/docs/hosts/source-code-analysis.md`.
   - Remove all live build/config references: `AgentMcpHelper.slnx`, `tests/AgentSession.MCP.ArchitectureTests/ArchitecturePolicy.cs`, `.vscode/launch.json`, `.vscode/tasks.json`, `installer/hosts.json`, `installer/lib/hosts.js`, `installer/test/hosts.test.js`, `installer/docs/MCP-CLIENT-CONFIG.md`, `installer/README.md`.
   - Remove the `AGENTS.md` SourceCodeAnalysis MCP section (lines 3-32) and all SourceCodeAnalysis docs/evidence (`docs/architecture/roslyn-cold-start-optimization.md`, `docs/architecture/source-code-analysis-*.md`, `wiki/AspNetIntelligence/README.md`, `Requirements/Roslyn_MCP_Implementation_Requirements.md`, root `sca-full.txt`, `mcp-tool-tests/**` SourceCodeAnalysis references, `KnowledgeBase/Plans/**` SourceCodeAnalysis files), editing only SourceCodeAnalysis content inside mixed files.
   - Remove the now-unused `Microsoft.CodeAnalysis.CSharp.Workspaces` version from `Directory.Packages.props` (verify no remaining consumer).

2. Migrate to .NET SDK 11.0.101 — **BREAKING** (SDK/framework bump)
   - Update `global.json` from `10.0.401` to `11.0.101` and retarget frameworks from `net10.0` to `net11.0`, plus any package/configuration updates required to build and test cleanly. The concrete "required updates" set is recorded in `design.md` and `tasks.md`.

3. ExecuteApi multipart/form-data and all response kinds — **BREAKING** (capability contract/DTO shape)
   - Request: add a structured parts model (body content type + list of parts: name, value, fileName, fileContentType, contentBase64) and build `MultipartFormDataContent` / `FormUrlEncodedContent` automatically. Keep the existing JSON string `body` backward compatible.
   - Response: add a structured envelope on `ApiExecutionResultDto` (response content type + result-kind discriminator `json`/`text`/`data`/`multipart`/`files`/`stream`, parsed multipart parts/files, truncation flag). Return JSON/text bodies inline; return binary/data, multipart, files, and stream responses as files with the correct extension plus metadata (path, name, filename, content type, headers, size). Preserve the existing request `ContentType`/`HasBody` semantics by adding response fields rather than repurposing them.
   - Output: add a configurable response output directory to the MCP host service settings; when unset, `ExecuteApi` returns a clear configuration error.
   - Policy unchanged: GET sends no body; DELETE stays forbidden; POST/PUT/PATCH (including multipart/form) still require `Sql:TestDatabaseConfirmed=true`; `ResponseMaxBytes` truncation semantics are preserved.

## Capabilities

### New Capabilities

- `aspnet-intelligence-api-testing`: Multipart/form request construction and a structured, result-kind-aware response envelope for the AspNetIntelligence `execute_api` capability, including file output for non-inline response kinds.

### Modified Capabilities

None. No existing spec covers SourceCodeAnalysis, AspNetIntelligence API execution, or the build SDK; the retirement and SDK migration are structural changes recorded in Impact, `design.md`, and `tasks.md`.

## Impact

- Build and configuration: `AgentMcpHelper.slnx`, `tests/AgentSession.MCP.ArchitectureTests/ArchitecturePolicy.cs`, `global.json`, `Directory.Build.props`, `Directory.Packages.props`, `.vscode/launch.json`, `.vscode/tasks.json`.
- Installer: `installer/hosts.json`, `installer/lib/hosts.js`, `installer/test/hosts.test.js`, `installer/docs/hosts/source-code-analysis.md` (deleted), `installer/docs/MCP-CLIENT-CONFIG.md`, `installer/README.md`.
- Documentation and evidence: `AGENTS.md`, `docs/architecture/roslyn-cold-start-optimization.md`, `docs/architecture/source-code-analysis-*.md`, `wiki/AspNetIntelligence/README.md`, `Requirements/Roslyn_MCP_Implementation_Requirements.md`, `sca-full.txt`, `mcp-tool-tests/**`, `KnowledgeBase/Plans/source-code-analysis-*`.
- Contracts (`AgentSession.MCP.AspNetIntelligence.Contracts`): `Capabilities/IAspNetIntelligenceTestingCapabilities.cs`, `Testing/ApiExecutionResultDto.cs`, new request-part and response-part/file DTOs.
- Module (`AgentSession.MCP.AspNetIntelligence`): `Capabilities/AspNetIntelligenceTestingCapabilities.cs`, `Configuration/McpServerOptions.cs` (new response output directory option).
- Host (`AgentSession.MCP.AspNetIntelligenceHost`): `AspNetIntelligenceTools.Testing.cs` (`execute_api` schema and description).
- Tests: `tests/AgentSession.MCP.AspNetIntelligence.Tests/MergedCapabilitiesTests.cs` plus new request-building and response-kind tests, `tests/AgentSession.MCP.ArchitectureTests`, and installer Node tests.
- Deleted trees: `src/Hosts/AgentSession.MCP.SourceCodeAnalysisHost/**`, `src/Modules/SourceCodeAnalysis/**`, `tests/AgentSession.MCP.SourceCodeAnalysis.Tests/**`, `benchmarks/AgentSession.MCP.SourceCodeAnalysis.Benchmarks/**`.
