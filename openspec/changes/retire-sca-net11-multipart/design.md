## Context

Motivation is in `proposal.md` (Why). This design covers the three ordered steps and the constraints that shape them, grounded in the current repository state.

Current state (evidence from the planning session):

- `TestingCapabilities.ExecuteApi` (`src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Capabilities/AspNetIntelligenceTestingCapabilities.cs:32-143`) sends JSON only (`new StringContent(body, Encoding.UTF8, "application/json")`, line 105-106) and decodes every response chunk with `Encoding.UTF8.GetString` (line 114-124), so binary/multipart/file/stream responses are lossy. The result DTO `ApiExecutionResultDto` (`.../Contracts/Testing/ApiExecutionResultDto.cs:3-17`) has a single `string? Body` and request-scoped `ContentType`/`HasBody` (derived from the request body at lines 67 and 140-141).
- Response reading is bounded by `McpServerOptions.ResponseMaxBytes` (default 262144, `Configuration/McpServerOptions.cs:15`), and `Truncated` is set from that cap.
- Policy is enforced in `ExecuteApi`: `DELETE` forbidden (72-76), only GET plus POST/PUT/PATCH (78-82), non-GET requires `Sql:TestDatabaseConfirmed` (84-88), `TargetApp:ExecutionBaseUrl` required (90-94). Errors use `ErrorCodes` (`src/AgentSession.MCP.Core/Tooling/ErrorCodes.cs`), which already defines `NotConfigured = "not_configured"` and `TestDatabaseNotConfirmed = "test_database_not_confirmed"`.
- The MCP tool surface is `AspNetIntelligenceTools.Testing.cs:10-21` (`execute_api`, capability access Write in `AspNetIntelligenceModuleRegistrationDescriptor.cs:31`). DI registration is in `AspNetIntelligenceServiceCollectionExtensions.cs:83-84`.
- Existing tests (`tests/AgentSession.MCP.AspNetIntelligence.Tests/MergedCapabilitiesTests.cs:11-94`) call `ExecuteApi(...)` positionally and assert `ContentType == "application/json"` for a JSON request body (line 44). These must keep passing.
- `global.json` pins SDK `10.0.401` (not installed; installed SDKs are 8.0.428, 9.0.304, 11.0.101). `Directory.Build.props:3` sets central `TargetFramework` = `net10.0`. `tests/AgentSession.MCP.IntegrationTests/AgentSession.MCP.IntegrationTests.csproj:36-37` hard-code `net10.0` worker/host output paths.
- The SourceCodeAnalysis surface (host project, module + contracts, tests, benchmarks, installer doc, policy entries, docs) is enumerated in the session evidence `evidence/entry-recon.md` sections 2.1-2.6.

Constraints: no new external services or credentials in tests; stdio MCP host has no REST surface; the `execute_api` tool schema must remain usable by existing callers; deletion must not remove unrelated content from mixed files.

## Goals / Non-Goals

**Goals:**

- Remove every live build, architecture-policy, installer, documentation, and agent-instruction reference to SourceCodeAnalysis so the solution, architecture tests, and installer tests are coherent after deletion.
- Move the solution to the installed .NET SDK `11.0.101` and `net11.0` so the canonical `dotnet build`/`dotnet test` run.
- Extend `execute_api` to build multipart/form and form-urlencoded requests from a structured parts model and return a structured, result-kind-aware response envelope, writing non-inline response kinds to files in a configured directory.

**Non-Goals:**

- No replacement source-analysis MCP server is introduced; the retired tool surface is simply removed.
- No new MCP tool or capability id is added for multipart; the existing `execute_api` tool and `IAspNetIntelligenceTestingCapabilities.ExecuteApi` contract are extended.
- No change to authentication (`IRequestAuth`), audit logging, or mutation policy semantics.
- No new third-party dependencies; request/response parsing uses BCL (`System.Net.Http`, `System.Net.Http.Headers`, `System.Text.Json`).
- No live network or database tests; new tests use a stub `HttpMessageHandler` through `IHttpClientFactory` and a temporary output directory.

## Decisions

### D1 — Retire SourceCodeAnalysis by deleting trees and editing live references only

Delete the exact trees from the user decision: `src/Hosts/AgentSession.MCP.SourceCodeAnalysisHost/`, `src/Modules/SourceCodeAnalysis/` (both module and `.Contracts`), `tests/AgentSession.MCP.SourceCodeAnalysis.Tests/`, `benchmarks/AgentSession.MCP.SourceCodeAnalysis.Benchmarks/`, and `installer/docs/hosts/source-code-analysis.md`. Then edit only the reference lines listed in `evidence/entry-recon.md` section 2.1: `AgentMcpHelper.slnx:13,29-32,41,48`, `ArchitecturePolicy.cs:12,28,39-41,74-76,176-179,255,287,371`, `.vscode/launch.json:79-116,144`, `.vscode/tasks.json:128-147`, `installer/hosts.json:36-45`, `installer/lib/hosts.js:20-25`, `installer/test/hosts.test.js:11-19,40`, `installer/docs/MCP-CLIENT-CONFIG.md:66-73`, `installer/README.md:44`.

Documentation/evidence removal: delete SourceCodeAnalysis-only docs (`docs/architecture/source-code-analysis-*.md`, `Requirements/Roslyn_MCP_Implementation_Requirements.md`, root `sca-full.txt`, `mcp-tool-tests/source_code_analysis-2026-11-05/*`, `KnowledgeBase/Plans/source-code-analysis-*.md`) and edit mixed files to remove only SourceCodeAnalysis content (`AGENTS.md:3-32`, `docs/architecture/roslyn-cold-start-optimization.md`, `wiki/AspNetIntelligence/README.md:18`, `mcp-tool-tests/aspnet_intel-2026-11-05/findings.md:12`, `mcp-tool-tests/r2-testing/aspnet_intel-2026-11-05-r2/requests-responses.md:6`). In `AGENTS.md` the SourceCodeAnalysis section is removed leaving a minimal repo-instructions header; no replacement tool guidance is invented.

Remove `Microsoft.CodeAnalysis.CSharp.Workspaces` from `Directory.Packages.props:8` after confirming no surviving csproj references it (only the deleted module used it); `Microsoft.CodeAnalysis.CSharp:7` stays because AspNetIntelligence retains it (policy `AspNetIntelligencePackages`).

Alternative rejected: leaving docs/history intact. The user explicitly chose full removal, and stale docs pointing at a removed server are misleading. Mixed-file edits are used instead of deletion so unrelated content is preserved.

### D2 — Migrate to .NET SDK 11.0.101 (step 2, after retirement)

Concrete required-update set:

- `global.json`: `version` `10.0.401` -> `11.0.101` (keep `rollForward: latestPatch`, `allowPrerelease: false`).
- `Directory.Build.props:3`: `TargetFramework` `net10.0` -> `net11.0` (all projects inherit this central value; no per-project overrides remain after step 1 deletes the SCA fixture csproj files).
- `tests/AgentSession.MCP.IntegrationTests/AgentSession.MCP.IntegrationTests.csproj:36-37`: replace hard-coded `net10.0` worker/host output paths with `net11.0`.
- Package upgrades: bump `Directory.Packages.props` entries only where the `net11.0` build/test fails or emits new incompatibility (for example Microsoft.Extensions.* `10.0.12`, `Microsoft.NET.Test.Sdk` `17.14.1`, xunit versions). Central package versions that remain compatible are left unchanged to keep the diff minimal. `Microsoft.CodeAnalysis.CSharp` `4.14.0` is a netstandard2.0 library and is expected to remain compatible; it is bumped only if the AspNetIntelligence build requires it.
- Verification: `dotnet build AgentMcpHelper.slnx --nologo`, then the canonical test commands.

Alternative rejected: installing SDK `10.0.401` (user explicitly chose migration to 11.0.101). Alternative rejected: multi-targeting `net10.0;net11.0`; the user asked for a complete move, and multi-targeting would expand the test matrix without a consumer requirement.

### D3 — Extend `ExecuteApi` additively; keep the JSON string `body` behavior

Extend the interface method with new optional parameters placed before `CancellationToken` (the only in-repo implementer is `TestingCapabilities`, and in-repo call sites — `AspNetIntelligenceTools.Testing.cs` and the existing `MergedCapabilitiesTests` calls — are updated to pass `cancellationToken:` explicitly). Parameters added: `string? bodyContentType = null` and `IReadOnlyList<ApiRequestPartDto>? parts = null`. The existing `body` string remains the JSON path.

`ApiExecutionResultDto` is a positional record. New response fields are appended after the existing parameters with defaults so existing positional construction keeps compiling: `ResponseContentType`, `ResponseKind`, `ResponseFiles` (`IReadOnlyList<ApiResponseFileDto>?`), `ResponseParts` (`IReadOnlyList<ApiResponsePartDto>?`), `ResponseBodyBase64` (`string?`). Existing fields `ContentType`/`HasBody` keep describing the request; `Body` keeps carrying the inline text response for `json`/`text` kinds.

New DTOs in `.../Contracts/Testing/`:
- `ApiRequestPartDto(string Name, string? Value, string? FileName, string? FileContentType, string? ContentBase64)`.
- `ApiResponseFileDto(string Path, string Name, string? FileName, string? ContentType, IReadOnlyDictionary<string,string>? Headers, long SizeBytes)`.
- `ApiResponsePartDto(string Name, string? FileName, string? ContentType, IReadOnlyDictionary<string,string>? Headers, long SizeBytes, string? Content, string? FilePath, string? ContentBase64)`.

Alternative rejected: a new request DTO overload of `ExecuteApi`. A second method would split how the MCP tool reflects parameters and add an unnecessary overload; trailing optional parameters keep the tool flat and the existing tests source-compatible (with the explicit `cancellationToken:` named call-site update).

### D4 — Structured request building

Request content selection in `ExecuteApi` (applied only to non-GET; GET never sends a body):

0. Validation before any content is built (also applied to `dryRun` previews): a null part element, a blank part `Name`, a `Name` or `FileName` containing header-unsafe characters (`"`, CR, LF, or another control character), a `ContentBase64` that is not valid base64, a malformed `FileContentType` or `bodyContentType` media type, and oversized input (more than 100 parts, or one part whose `Value`/`ContentBase64` exceeds 1,048,576 characters) are rejected with `invalid_filter` before dispatch. Any remaining content-construction failure from the BCL header types (`FormatException`/`ArgumentException`) is reported as `invalid_filter` and never escapes as an unhandled exception.
1. If `parts` is non-empty: choose encoding from the parsed `bodyContentType` media type (a supplied value may carry parameters such as `charset`). `application/x-www-form-urlencoded` -> `FormUrlEncodedContent` built from parts that carry only a `Name`/`Value` (no `FileName`, `FileContentType`, or `ContentBase64`); when no supplied part is usable, return `invalid_filter`. Otherwise default to `multipart/form-data` -> `MultipartFormDataContent`; for each part: when `ContentBase64` is present, decode to `ByteArrayContent` with `FileContentType` (default `application/octet-stream`) and `FileName` on its `Content-Disposition`; otherwise, when `FileName` or `FileContentType` is present, add `StringContent(Value ?? "", UTF-8, FileContentType ?? "text/plain")` under the part `Name` with `FileName`; otherwise add `StringContent(Value ?? "")` under the part `Name`.
2. Else if `body` is non-empty: parse `bodyContentType ?? "application/json"` with `MediaTypeHeaderValue` rules (parameters allowed) and send `StringContent` with that media type (backward-compatible JSON default).
3. Else no content.

The result's request `ContentType` is the resolved request content type (`null` when no body; `application/json` for the JSON-string default; the explicit `bodyContentType` when supplied; the multipart or form content type when parts are used) and `HasBody` reflects whether a body was attached. For `dryRun`, the same resolution is applied without dispatch, so previews report the effective content type.

### D5 — Response classification and kind discriminator

After `SendAsync(..., HttpCompletionOption.ResponseHeadersRead)`, read raw bytes up to `ResponseMaxBytes` (preserve bytes, do not unconditional UTF-8 decode). Classify using the response `Content-Type` and headers, with precedence:

1. `multipart/*` -> kind `multipart` (parse parts).
2. `Content-Disposition` disposition type `attachment` with a file name -> kind `files`.
3. `text/event-stream` -> kind `stream`.
4. `application/json`, `application/*+json`, `text/json` -> kind `json` (inline text).
5. `text/*` (remaining) -> kind `text` (inline text).
6. A chunked response without a `Content-Length` -> kind `stream`.
7. Any other content (e.g., `application/octet-stream`, images, pdf) -> kind `data`.

This order satisfies every acceptance scenario in `specs/aspnet-intelligence-api-testing/spec.md`: a `multipart/*` response is always parsed; a `Content-Disposition` attachment is always written as a file with its name and extension, whatever its media type or transfer framing; a JSON or plain-text response is always returned inline, even when the transport is chunked; and a `text/event-stream` response or an untyped chunked body is streamed to a file. A `Content-Disposition: attachment` without a file name, and any response with no media type, fall through to the media-type rules and default to `data`. A zero-byte response keeps the inline empty-body behavior described below.

`ResponseKind` values are therefore `json`, `text`, `data`, `multipart`, `files`, `stream`. The decision text enumerated `json/data/multipart/files/stream` while requiring JSON/text inline and binary/data as files; `text` is included as an explicit inline kind because plain-text responses must be returned inline as text, not base64 and not as a file. This is recorded as an assumption for the user to confirm at proposal review.

Payload representation:
- `json`, `text`: `Body` holds the decoded text, `ResponseKind` and `ResponseContentType` set, `Body`-style truncation flag preserved.
- `data`, `files`, `stream`: written to a file (D6); `ResponseFiles` carries the descriptor(s).
- `multipart`: each part produced as `ApiResponsePartDto`; text parts (a `text/*`, JSON, or XML media type, or no media type) keep `Content` inline, binary parts are written to files and carry `FilePath`; `ContentBase64` stays null (reserved). `ResponseParts` carries the descriptors.

Alternative rejected: classifying solely by a well-known content-type map without the stream/attachment rules. Attachment and event-stream responses are common non-JSON cases and need header-based detection.

### D6 — File output for non-inline responses

Add `ResponseOutputDirectory` (string, default empty) to `McpServerOptions` (`Section = "McpServer"`), i.e. the MCP host service settings. When a response kind requires file output (`data`, `multipart`, `files`, `stream`) and `ResponseOutputDirectory` is blank, return `ToolResult<ApiExecutionResultDto>.Fail(ErrorCodes.NotConfigured, "McpServer:ResponseOutputDirectory is not configured; the request was dispatched (HTTP <status>) and the response was not captured.", ...)` and write nothing.

When configured, create the directory if missing and write each file with a unique name (for example a GUID/time-based prefix plus the sanitized response file name or a default name). The extension is taken from the response `Content-Disposition` file name when present; otherwise derived from the `Content-Type` (`application/json` and `*+json` -> `.json`, `application/xml` and `*+xml` -> `.xml`, `text/plain` -> `.txt`, `text/csv` -> `.csv`, `text/html` -> `.html`, `application/pdf` -> `.pdf`, `image/png` -> `.png`, `image/jpeg` -> `.jpg`, `image/gif` -> `.gif`, `image/webp` -> `.webp`, `application/zip` -> `.zip`, `application/octet-stream` -> `.bin`, `text/event-stream` -> `.txt`, unknown/absent -> `.bin`). The returned `ApiResponseFileDto` carries the absolute path, generated name, response file name, content type, response headers, and byte size. `ResponseMaxBytes` still bounds how many bytes are written; when the cap is exceeded, `Truncated` is true and only the bounded content is written.

The directory check happens after the request has been dispatched and the response received (a JSON or text response must still succeed inline with no directory set), so both `not_configured` failures state that the request was already dispatched and include the observed HTTP status code (the unwritable-directory failure additionally carries the directory and the OS message). A caller therefore never mistakes the error for "nothing was sent".

Alternative rejected: writing next to the target app or into the current working directory. An explicit configured directory keeps side effects predictable and lets the calling agent locate files reliably.

### D7 — Policy and request metadata preserved

Policy checks (DELETE forbidden, GET-only reads, POST/PUT/PATCH mutations, `Sql:TestDatabaseConfirmed` gate, `TargetApp:ExecutionBaseUrl` gate, `IRequestAuth`) stay as-is and apply to multipart/form requests identically. Request `ContentType`/`HasBody` remain request-scoped; the existing assertion `ContentType == "application/json"` in `MergedCapabilitiesTests` remains valid. Contradiction guard: multipart POST succeeds only when the test database is confirmed; with it unset the call still returns `test_database_not_confirmed`.

### D8 — Test strategy

Add tests in `tests/AgentSession.MCP.AspNetIntelligence.Tests` using a stub `HttpMessageHandler` (no external network) and a temp `ResponseOutputDirectory`:
- Multipart request builder produces `multipart/form-data` with boundary and a file part with file name/content type (with and without `ContentBase64`); form-urlencoded produces expected fields; JSON string body unchanged; GET attaches no content.
- Malformed part input (null element, blank name, quote/control characters in name or file name, invalid base64, malformed media type, over-cap part count/size) returns `invalid_filter` without dispatch, in both dispatch and preview.
- Response classification for json, text, binary/data, multipart, files, stream, including the precedence edges: chunked JSON and chunked text stay inline, a `text/*` or chunked attachment becomes `files`, an `application/octet-stream` chunked response stays `stream`.
- File output written with correct extension and bytes (json/xml/csv/html/image extensions); unset directory returns `not_configured` naming the dispatched status code.
- Truncation flag for an oversized response.
- Policy: multipart POST without confirmed DB rejected; DELETE rejected.
Keep/update existing `MergedCapabilitiesTests` call sites. Architecture tests and installer node tests are re-run after retirement.

## Risks / Trade-offs

- Including a `text` kind alongside the enumerated `json/data/multipart/files/stream` -> documented assumption in D5; confirm at review; if the user prefers exactly five kinds, map `text` into `data` with inline text.
- Writing binary/stream files under `ResponseMaxBytes` can yield partial files for very large payloads -> `Truncated` flag communicates this; consumers must check it before trusting a complete file.
- Retargeting to `net11.0` may surface new analyzer warnings or package incompatibilities under `WarningLevel=10` -> `TreatWarningsAsErrors` is false, so warnings don't block; package bumps limited to what the build/test requires.
- Removing SourceCodeAnalysis entries from `ArchitecturePolicy.ExpectedSolutionProjects` is mandatory; otherwise `Real_solution_inventory_is_exact` reports `SOLUTION_INVENTORY_MISSING` -> delete the expected inventory and policy clauses together with the slnx entries.
- Installer tests assert the exact host list -> update `hosts.json`, `hosts.js`, and `hosts.test.js` together with the deleted doc so `installer/test/hosts.test.js` passes.
- Deleting SCA docs inside mixed files could drop unrelated content -> edit only the SourceCodeAnalysis lines; validate with a diff read before committing.
- Retiring SCA removes the `SourceCodeAnalysis.Tests` compile error (CS7036) only if the whole project is deleted -> confirm the project folder is removed, not fixed.

## Migration Plan

Ordered, each step independently reviewable and revertible via git:

1. **Retire SourceCodeAnalysis** (D1): delete the trees, edit live references, remove docs/AGENTS.md SCA content, drop the unused Roslyn Workspaces package. Verify: `dotnet build` (after step 2 SDK fix), `dotnet test tests/AgentSession.MCP.ArchitectureTests`, and `node --test test/*.js` in `installer/`.
2. **Migrate to .NET SDK 11.0.101** (D2): update `global.json`, `Directory.Build.props`, IntegrationTests `net10.0` paths, and any package version required. Verify: canonical `dotnet build AgentMcpHelper.slnx --nologo` and `dotnet test` succeed; record any baseline test failures separately.
3. **ExecuteApi multipart + response kinds** (D3-D8): add DTOs, extend interface/implementation/tool, add output directory option, tests. Verify: `dotnet test tests/AgentSession.MCP.AspNetIntelligence.Tests/AgentSession.MCP.AspNetIntelligence.Tests.csproj --nologo`.

Rollback: revert per step; step 3 is additive at the DTO/parameter level, and steps 1-2 are build/config changes revertible independently.

## Open Questions

- Exact response output file naming scheme and whether old response files should be pruned/retained (for example a retention window) — can be settled during implementation without changing the specs or approach; default is unique per-response names with no automatic pruning.
- Whether the calling agent needs an inline base64 copy for small binary payloads in addition to the file path — default is file path plus metadata; `ApiExecutionResultDto.ResponseBodyBase64` and `ApiResponsePartDto.ContentBase64` are present in the contract as reserved fields and stay null in this change (documented in the tool description and wiki). Can be tuned later without changing the kind discriminator.
