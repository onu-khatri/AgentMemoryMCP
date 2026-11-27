---
kind: implementation-plan
status: Approved
scope: tool-surface
change: aspnet-intel-tool-remediation
task: remove-aspnet-intel-non-replacement-tools
created_at: 2026-11-06
plan_version: 1
sequence: 1
approved_by: automated-plan-review-approval
approved_at: 2026-11-06
approval_notes: "Review passed: removal set is evidence-backed, replacements are retained, host/contracts/tests/wiki impacts are covered, and the 35->31 count is consistent. No material gap or contradiction."
---

# Plan C — Remove aspnet_intel tools with no replacement (35 → 31)

## Goal

- Remove the four tools whose names assert a capability this host cannot provide and
  whose useful behaviour is already available elsewhere:
  - `get_live_schema_fingerprint` — never measures live SQL; returns the snapshot hash.
  - `search_snapshot_tables` — duplicate of `search_ef_entities`.
  - `get_ef_entity_details` — returns the snapshot, not the compiled EF model; duplicate
    of `get_snapshot_table_schema`.
  - `detect_pending_model_changes` — permanently `unavailable`; `compare_schema_sources`
    is the drift entry point.
- Keep `get_snapshot_fingerprint` (merged later into `get_snapshot_info`),
  `search_ef_entities`, `get_snapshot_table_schema`, and `compare_schema_sources`.
- Reduce the exposed surface from 35 to 31 before Plan A merges the remaining
  duplicate tools.

## Source evidence

- `mcp-tool-tests/aspnet_intel-2026-11-05/findings.md` — Remove table, per-tool action
  list, and verification log.
- `mcp-tool-tests/aspnet_intel-2026-11-05/requests-responses.md` — tools 7, 12, 15,
  17, and verification V1.

## Sequence

Execution order is **Plan C → Plan A → Plan B**:

1. Remove the four non-replacement tools (this plan).
2. Merge the 18 duplicate tools into four consolidated tools plus existing targets
   (Plan A).
3. Fix correctness defects on the final 17-tool surface (Plan B).

This differs from the findings section order (`merge`, `fix`, `remove`) to avoid
fixing tools that are about to disappear and to keep the fix plan focused on the final
surface.

## Changes

### `src/Hosts/AgentSession.MCP.AspNetIntelligenceHost/AspNetIntelligenceToolNames.cs` — Modify
**Why:** The host-owned manifest must not advertise removed tools.
**Done when:** The constants `GetLiveSchemaFingerprint`, `SearchSnapshotTables`,
`GetEfEntityDetails`, and `DetectPendingModelChanges` are gone; every remaining
constant is still referenced.

### `src/Hosts/AgentSession.MCP.AspNetIntelligenceHost/AspNetIntelligenceTools.Schema.cs` — Modify
**Why:** Remove the `[McpServerTool]` methods so the MCP surface drops to 31.
**Done when:** These methods are gone:
- `GetLiveSchemaFingerprint`
- `SearchSnapshotTables`
- `GetEfEntityDetails`
- `DetectPendingModelChanges`

Update the surviving descriptions:
- `search_ef_entities` — canonical snapshot/entity search.
- `get_snapshot_table_schema` — canonical single-table schema reader.
- `compare_schema_sources` — the drift entry point; note that runtime EF model
  compilation is unavailable in this host.
- `get_snapshot_fingerprint` — snapshot fingerprint only (not live).

### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence.Contracts/Capabilities/IAspNetIntelligenceSchemaCapabilities.cs` — Modify
**Why:** The contract must match the host surface.
**Done when:** `GetLiveSchemaFingerprint`, `SearchSnapshotTables`, `GetEfEntityDetails`,
and `DetectPendingModelChanges` are removed from the interface.

### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/Capabilities/AspNetIntelligenceSchemaCapabilities.cs` — Modify
**Why:** Remove implementations and unused dependencies.
**Done when:** The four implementations are removed; the class still compiles with the
remaining methods and no unused fields/usings.

### `src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence.Contracts/DataAccess/PendingModelChangesDto.cs` — Delete
**Why:** Only `detect_pending_model_changes` used it.
**Done when:** No reference remains anywhere in the solution.

### `src/Hosts/AgentSession.MCP.AspNetIntelligenceHost/AspNetIntelligenceModuleRegistrationDescriptor.cs` — Modify
**Why:** Capability registration must expose exactly 31 operations.
**Done when:** The four capability entries are removed and the list count is 31.

### `tests/AgentSession.MCP.AspNetIntelligence.Tests/ToolManifestTests.cs` — Modify
**Why:** Lock the new surface.
**Done when:**
- `RegistrationDescriptor_ExposesExactly35Capabilities` becomes 31.
- A new test asserts the removed operation ids are absent.
- Unique-operation-id and contract-count tests still pass.

### Tests and docs — Modify
**Why:** Remove stale references and prevent regressions.
**Done when:**
- `grep` finds no production/test reference to the four removed tool names or DTO.
- These wiki pages no longer document the removed tools:
  - `wiki/AspNetIntelligence/tools/drift-tools.md` — `get_live_schema_fingerprint`
  - `wiki/AspNetIntelligence/tools/ef-tools.md` — `get_ef_entity_details`
  - `wiki/AspNetIntelligence/tools/snapshot-tools.md` — `search_snapshot_tables`
  - `wiki/AspNetIntelligence/tools/migration-tools.md` — `detect_pending_model_changes`
- The replacement tool is named in each affected page:
  `get_snapshot_fingerprint`, `get_snapshot_table_schema`, `search_ef_entities`,
  and `compare_schema_sources` respectively.
- `wiki/AspNetIntelligence/overview.md` and any tool index are updated if they list
  the removed names.

## Ordered steps

### Phase 0 — Preflight
- [ ] 0.1 Confirm the current build is green before editing.
- [ ] 0.2 Record the current 35-tool manifest.
- [ ] 0.3 Locate every reference to the four removed tools, their DTOs, and their
  interface methods.

### Phase 1 — Manifest and host surface
- [ ] 1.1 Remove the four tool-name constants.
- [ ] 1.2 Remove the four `[McpServerTool]` methods.
- [ ] 1.3 Remove the four capability descriptor entries.
- [ ] 1.4 Update the surviving tool descriptions listed above.

### Phase 2 — Contracts and implementations
- [ ] 2.1 Remove the four methods from the schema capability interface.
- [ ] 2.2 Remove the implementations.
- [ ] 2.3 Delete `PendingModelChangesDto` if unreferenced.
- [ ] 2.4 Remove unused `using` directives and fields.

### Phase 3 — Tests and docs
- [ ] 3.1 Update the manifest count to 31.
- [ ] 3.2 Add a removed-tools are absent test.
- [ ] 3.3 Update/delete tests that call the removed methods.
- [ ] 3.4 Update docs and descriptions to point at the replacements.

### Phase 4 — Validation
- [ ] 4.1 Build the solution with 0 errors.
- [ ] 4.2 Run `AgentSession.MCP.AspNetIntelligence.Tests`.
- [ ] 4.3 Run `AgentSession.MCP.ContractTests`.
- [ ] 4.4 Start the host and verify `tools/list` contains 31 tools.
- [ ] 4.5 Verify the four removed names are absent and the replacement tools still
  answer:
  - `search_ef_entities`
  - `get_snapshot_table_schema`
  - `get_snapshot_fingerprint`
  - `compare_schema_sources`
- [ ] 4.6 Record results in
  `KnowledgeBase/Plans/aspnet-intel-tool-removal.post-plan-evidence.md`.

## Validation

- `dotnet build AgentMcpHelper.slnx` → 0 errors.
- `dotnet test tests/AgentSession.MCP.AspNetIntelligence.Tests/...` → all pass.
- `dotnet test tests/AgentSession.MCP.ContractTests/...` → all pass.
- Live manifest reports exactly 31 tools.
- No architectural violation is introduced.

## Risks and mitigations

- **Breaking consumers:** search the repository and docs for the four names before
  removal; the findings and this plan record the replacement for each.
- **Hidden test references:** delete or rewrite tests in the same change; do not leave
  skipped tests.
- **`PendingModelChangesDto` reuse:** delete only after a repository-wide reference
  check.

## Rollback

- Revert the single PR. The change is confined to the AspNetIntelligence host,
  contracts, capability implementation, one DTO, and tests.

## References

- `mcp-tool-tests/aspnet_intel-2026-11-05/findings.md`
- `mcp-tool-tests/aspnet_intel-2026-11-05/requests-responses.md`
- `KnowledgeBase/Plans/aspnet-intel-tool-merge.md`
- `KnowledgeBase/Plans/aspnet-intel-defect-fixes.md`
