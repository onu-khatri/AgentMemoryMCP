# Business Requirements — AgentMemoryMCP Enhancement, Gaps, and Blockers

> **Document type:** Business Requirements (BR) — gap analysis and enhancement scope
> **Project:** AgentMemoryMCP (standalone .NET 10 MCP platform)
> **Author:** Principal Architect review
> **Date:** 2026-10-17
> **Status:** Draft for engineering review
> **Audience:** Agentic AI (implementation planners), platform engineers, delivery orchestrator

---

## 1. Purpose and scope

This document captures the real enhancement scope, existing gaps, issues, must-have corrections, and potential blockers of the `AgentMemoryMCP` repository. It is derived from direct inspection of the working tree (branch `main`), the active OpenSpec change `standalone-mcp-modular-solution-foundation`, the user story `ARCH-MCP-001`, and the architecture authority `UserStory/References/standalone-mcp-server-architecture-requirements-dotnet10.md`.

It is written so an agentic implementation planner can convert each requirement below into OpenSpec changes / user stories / implementation plans without additional human re-interpretation. Each requirement has a stable ID, severity, evidence, MUST/SHOULD intent, acceptance criteria (WHEN/THEN), and dependencies.

### 1.1 Non-goals of this document

- It does NOT re-specify the already-established MCP tool surface (26 tools, canonical storage, session/memory semantics). Those remain public contracts.
- It does NOT prescribe a production identity provider, cloud vendor, or Kubernetes platform (still deferred).
- It does NOT ask to change existing tool names or schemas.

### 1.2 Source of truth

- Architecture authority: `UserStory/References/standalone-mcp-server-architecture-requirements-dotnet10.md` (40 sections).
- Current behavior specs: `openspec/specs/*/spec.md`.
- Active change: `openspec/changes/standalone-mcp-modular-solution-foundation/` (proposal, design, tasks, spec).
- User story: `UserStory/standalone-mcp-server-architecture.US.md` (ARCH-MCP-001, GitHub issue #1).

---

## 2. Current-state assessment (evidence)

| Area | State |
| --- | --- |
| Multi-project build graph | Established. `src/` (Host, StdioHost, Protocol, Core, Infrastructure, ServiceDefaults), `src/Modules/{Session,AgentMemory}` (each + Contracts), `tests/` (6 projects), `benchmarks/`. Verified in `AgentMemoryMCP.slnx`. |
| Production code migration | Complete. Core, Protocol, both modules, Infrastructure, ServiceDefaults, Host, StdioHost all build in Release. |
| HTTP host (Streamable HTTP) | Implemented. Stateless mode, local bearer auth, scope policies, rate limiting, health/readiness, request-context mapping, exception handler, `/mcp` mapping. |
| Stdio compatibility host | Implemented. Uses same Protocol/Core/modules; fixed process identity. |
| **Solution build** | **BROKEN.** `dotnet build AgentMemoryMCP.slnx -c Release` fails with 10 errors, all in `benchmarks/AgentSession.MCP.Benchmarks` (references deleted monolithic `AgentSession.MCP` project + old namespaces). OpenSpec task 9.6 unchecked. |
| CI | **STALE.** `.github/workflows/ci.yml` still builds/publishes `AgentSession.MCP/AgentSession.MCP.csproj` and tests `AgentSession.MCP.Tests/AgentSession.MCP.Tests.csproj`, neither of which is in the current solution. |
| Verification test layers | Partially populated. UnitTests (6 files), IntegrationTests (24 files), ArchitectureTests (12 files), ContractTests (1 test file for 26 tools), **EndToEndTests (0 test files — empty scaffold)**. Tasks 9.1–9.6 unchecked. |
| Deployment assets | **Missing.** No `deploy/` folder, no Dockerfile, no `compose.yaml`, no environment examples. Task 10.1 unchecked. |
| Documentation | **STALE.** `README.md` and `wiki/Dev/*` still describe the old monolithic layout (`AgentSession.MCP/Program.cs`, `Tools/`, `Services/`, `Extensions/`) and old run commands. Task 10.3 unchecked. |
| Repository hygiene | Orphaned root folders `AgentSession.MCP/`, `AgentSession.MCP.Tests/`, `AgentSession.MCP.Benchmarks/`, `AgentSession.MCP.TestWorker/` remain (not in `.slnx`). Uncommitted staged work: deletion of `Requirements/standalone-mcp-server-architecture-requirements-dotnet10.md` (moved to `UserStory/References/`) + `.gitignore` change. |

---

## 3. Severity legend

| Tag | Meaning | Action window |
| --- | --- | --- |
| `P0-BLOCKER` | Build/CI is broken or a hard architectural violation; must be resolved before any further delivery. | Immediate |
| `P1-MUST` | Required by the architecture authority; unshipped but non-blocking to the current single-process stdio path. | This milestone |
| `P2-SHOULD` | Meaningful improvement or incomplete verification; low immediate risk. | Near-term |
| `P3-DEFERRED` | Explicitly deferred evolution (identity provider, cloud, task store, etc.) that needs a decision record. | Later / decision |

---

## 4. Requirements register

### 4.1 P0 — Blockers (build and CI correctness)

#### BR-01 [P0-BLOCKER] Fix the solution build
- **Statement:** The solution MUST build cleanly in Release from a fresh restore.
- **Evidence:** `dotnet build AgentMemoryMCP.slnx -c Release --no-restore` → 10 errors in `benchmarks/AgentSession.MCP.Benchmarks/Program.cs` (CS0234/CS0246). Its `.csproj` references `..\..\AgentSession.MCP\AgentSession.MCP.csproj` (deleted) and `Program.cs` uses obsolete namespaces (`AgentSession.MCP.Extensions`, `.Observability`, `.Services`, `.Tools`, `.Helpers`).
- **WHEN** a fresh `dotnet restore && dotnet build AgentMemoryMCP.slnx -c Release` runs
- **THEN** it succeeds with zero errors and no dangling project references.
- **Corrective direction (smallest):** either (a) migrate `AgentSession.MCP.Benchmarks` to reference the new assemblies it actually measures (`Core`, module contracts, and the observability packages it needs), or (b) remove it from `.slnx` if the benchmark is no longer maintained. This is exactly OpenSpec task 9.6.
- **Dependencies:** none.
- **Owner:** platform engineer.

#### BR-02 [P0-BLOCKER] Rewire CI to the new solution
- **Statement:** CI MUST exercise the migrated solution and MUST fail the job on a build or architecture/contract regression.
- **Evidence:** `.github/workflows/ci.yml` still runs `dotnet test AgentSession.MCP.Tests/AgentSession.MCP.Tests.csproj` and `dotnet publish AgentSession.MCP/AgentSession.MCP.csproj`, and emits `AgentSession.MCP.exe`. Neither project exists in the current graph.
- **WHEN** CI runs on push/PR
- **THEN** it performs: deterministic restore → format check → Release build → UnitTests → ArchitectureTests → IntegrationTests → ContractTests → security/dependency scan → container build → applicable EndToEnd tests, with a seeded architecture/contract regression failing the pipeline.
- **Corrective direction:** rewrite `ci.yml` against `AgentMemoryMCP.slnx`, new test projects under `tests/`, and the `StdioHost`/`Host` publish targets. Add format-check and security/dependency scanning steps (authority §30, task 10.2).
- **Dependencies:** BR-01 (build must pass first), BR-06 (deploy assets), BR-05 (tests populated).
- **Owner:** platform engineer.

### 4.2 P1 — Must-have (authority compliance and delivery closure)

#### BR-03 [P1-MUST] Complete the layered verification test population
- **Statement:** Each test layer MUST contain real coverage, not empty scaffolds.
- **Evidence:** `tests/AgentSession.MCP.EndToEndTests` has 0 test files (only `.csproj`). `ContractTests` has 1 file (`CapabilityContractBaselineTests.cs`) for 26 tools. OpenSpec tasks 9.1–9.5 unchecked.
- **WHEN** `dotnet test AgentMemoryMCP.slnx -c Release` runs
- **THEN** it produces meaningful pass/fail for: Core policy/validation/mapping/error tests (Unit), canonical-filesystem/auth/module-adapter/restart/concurrency/provider-degradation tests (Integration), independent-client HTTP+stdio discovery/invocation/authorization/validation/error/cancellation contract tests (Contract), and every architecture rule with a failing negative fixture (Architecture).
- **Corrective direction:** populate per the design.md §10 split; keep deterministic tests offline and record environment-dependent tests as skipped/unverified (not false success).
- **Dependencies:** BR-01.
- **Owner:** platform engineer + module owners.

#### BR-04 [P1-MUST] Provide End-to-End verification (host + container)
- **Statement:** The platform MUST have an End-to-End path that starts the independently deployable host and exercises an authorized existing tool flow.
- **Evidence:** EndToEndTests project is empty; no `deploy/` assets exist.
- **WHEN** E2E verification runs
- **THEN** it starts the host (process or container) with external config + canonical storage and verifies health/readiness, graceful shutdown, telemetry wiring, MCP discovery, an authorized existing-tool flow, restart continuity, and any supported shared-storage replica scenario; unavailable Docker/provider evidence is recorded as `unverified`, never as `passed`.
- **Corrective direction:** implement `tests/AgentSession.MCP.EndToEndTests` + `deploy/` assets together (BR-06).
- **Dependencies:** BR-01, BR-06.
- **Owner:** platform engineer.

#### BR-05 [P1-MUST] Add deployment and container assets
- **Statement:** The standalone host MUST be containerized and independently deployable with multi-replica support, health/readiness probes, graceful shutdown, external configuration, and OpenTelemetry export.
- **Evidence:** No `deploy/` folder exists (design.md §31, task 10.1 unchecked). Authority §31 requires containerization, replicas, probes, secret management, OTel export, stateless handling.
- **WHEN** deployment assets are applied
- **THEN** `deploy/Dockerfile`, `deploy/compose.yaml`, and `deploy/environments/` provide a buildable image, canonical-storage mount, non-secret local auth settings, health/readiness probes, and protocol-safe logging; the image builds and starts independently.
- **Corrective direction:** add `deploy/` per design.md decision §8; reuse the existing observability compose patterns.
- **Dependencies:** BR-01.
- **Owner:** platform engineer.

#### BR-06 [P1-MUST] Resolve multi-replica durable-state safety (or explicitly de-scope)
- **Statement:** The platform MUST NOT claim horizontal scaling while its durable state relies on a single process-local lock over a shared filesystem.
- **Evidence:** Canonical state is filesystem-backed and guarded by a process-local `RepositoryMutationLock` (see `src/AgentSession.MCP.Infrastructure/Storage/RepositoryMutationLock.cs`). Authority §8 and AC #8 require "multiple replicas without process-local critical state." The HTTP host is stateless only at the MCP session layer; the durable layer is NOT replica-safe. `design.md` "Risks/Trade-offs" already flags this.
- **WHEN** the platform is described as horizontally scalable
- **THEN** either (a) a cross-process/cross-node coordination mechanism is introduced and verified, or (b) the scaling claim is explicitly limited to "single writer per storage root" and documented as such in README, wiki, and any deployment material, with replica scenarios only claimed where actually verified.
- **Corrective direction:** write an ADR. Short-term: de-scope the claim and document the single-writer constraint honestly. Long-term: evaluate a durable distributed coordination seam (authority §8) without rewriting canonical formats.
- **Dependencies:** none (decision); BR-04/BR-05 must reflect the chosen claim.
- **Owner:** principal architect.

#### BR-07 [P1-MUST] Align authentication with the slice decision (pluggable JWT bearer)
- **Statement:** The HTTP host MUST support a pluggable standards-based bearer/JWT authentication model, not only a single hardcoded static token.
- **Evidence:** `src/AgentSession.MCP.Host/Security/LocalBearerAuthentication.cs` compares one configured static token via fixed-time compare and bakes `scope`/`client_id` claims. ARCH-MCP-001 Slice A decision says "pluggable JWT bearer model with a local test issuer"; authority §10 requires JWT/OAuth/OIDC/client-credentials + policy/scope authorization.
- **WHEN** an identity provider or test issuer is configured
- **THEN** the host validates standard bearer tokens (JWT) through the ASP.NET authentication pipeline, maps claims to the platform request context, and enforces policy/scope authorization, while retaining a provider-neutral local/CI fallback.
- **Corrective direction:** introduce a JWT bearer scheme wired behind configuration; keep the local static-token scheme as the CI/local fallback. Document the provider boundary.
- **Dependencies:** BR-06 (request-context already exists), architecture decision on issuer.
- **Owner:** platform engineer + security reviewer.

#### BR-08 [P1-MUST] Per-tool and operation-class rate limiting
- **Statement:** Rate limiting MUST be capable of accounting for tool name (and operation class), not only client+tenant.
- **Evidence:** `src/AgentSession.MCP.Host/RateLimiting/HostRateLimiter.cs` partitions by `client|tenant` only; the `operationId` (tool name) is received but ignored in `ResolvePartitionKey`. Authority §23 requires client/tenant/tool awareness and separate policies for cheap reads, expensive searches, writes, long-running jobs, admin tools.
- **WHEN** a single client floods one expensive tool
- **THEN** that tool is rate-limited without starving that client's cheap read tools, and one client cannot exhaust shared capacity.
- **Corrective direction:** add tool (or operation-class) to the partition key and expose per-class permit/window options.
- **Dependencies:** none.
- **Owner:** platform engineer.

#### BR-09 [P1-MUST] Enforce warnings as errors (production quality gate)
- **Statement:** Production projects MUST treat warnings as errors; analyzers and warnings policy MUST be enabled.
- **Evidence:** `Directory.Build.props` sets `TreatWarningsAsErrors=false` and `WarningLevel=10` but no analyzer set. `dotnet build` emits NU1510 warnings (redundant framework package refs in `IntegrationTests.csproj`).
- **WHEN** a production build produces a compiler/analyzer/NU warning
- **THEN** the build fails (or the warning is explicitly suppressed with justification) in production projects.
- **Corrective direction:** enable `TreatWarningsAsErrors` for `src/**` projects, fix NU1510 (remove auto-available `Microsoft.Extensions.*` references), add a documented suppressions policy.
- **Dependencies:** BR-01.
- **Owner:** platform engineer.

### 4.3 P2 — Should-do (improvement and hygiene)

#### BR-10 [P2-SHOULD] Refresh README and developer wiki to the new architecture
- **Statement:** All root/module docs MUST describe the final project map, dependency matrix, registration flow, configuration, local HTTP/stdio commands, storage assumptions, and future-module guidance.
- **Evidence:** `README.md` still instructs `dotnet run --project AgentSession.MCP/AgentSession.MCP.csproj`; `wiki/Dev/*` (02, 03, 05, etc.) reference `AgentSession.MCP/Program.cs`, `Tools/`, `Services/`, `Extensions/`.
- **WHEN** a new engineer follows the docs from a clean checkout
- **THEN** every path, link, and command resolves against the migrated solution.
- **Corrective direction:** task 10.3; update README, wiki Dev map, and add a `deploy/` usage section.
- **Dependencies:** BR-05, BR-06.
- **Owner:** platform engineer.

#### BR-11 [P2-SHOULD] Remove orphaned pre-migration folders
- **Statement:** The repository MUST NOT retain orphaned projects that are not in the solution.
- **Evidence:** root `AgentSession.MCP/` (only `bin`/`obj`), `AgentSession.MCP.Tests/` (old source + `TestResults/*.trx`), `AgentSession.MCP.Benchmarks/`, `AgentSession.MCP.TestWorker/` are not in `AgentMemoryMCP.slnx`.
- **WHEN** the repository is inspected
- **THEN** only solution-member projects (plus intentional fixtures/scripts) remain, and generated artifacts (`TestResults/`, `publish/`, `bin/`, `obj/`) stay git-ignored.
- **Corrective direction:** delete orphan folders; confirm `.gitignore` covers `TestResults/` and `publish/`.
- **Dependencies:** BR-01, BR-02.
- **Owner:** platform engineer.

#### BR-12 [P2-SHOULD] Commit the pending architecture-authority move cleanly
- **Statement:** Documentation moves MUST be atomic and traceable.
- **Evidence:** staged `deleted: Requirements/standalone-mcp-server-architecture-requirements-dotnet10.md` + `modified: .gitignore`; the file now lives at `UserStory/References/`. Any doc still linking the old path must be updated.
- **WHEN** the working tree is committed
- **THEN** the authority doc exists in exactly one canonical location and all references point there.
- **Corrective direction:** update references (README, wiki, design docs) then commit the move with a clear message.
- **Dependencies:** BR-10.
- **Owner:** platform engineer.

#### BR-13 [P2-SHOULD] Confirm observability metric coverage against authority §19
- **Statement:** The MCP-specific metric set (tool calls/failures/duration/timeout/cancelled, resource reads, prompt requests, active requests, integration duration/failures) with bounded dimensions MUST be verified.
- **Evidence:** observability is delegated to `OnuObservability.Mcp` (sibling repo) and consumed by both hosts; verification is a gap.
- **WHEN** a tool call is traced
- **THEN** the MCP→tool→core→dependency chain is visible and dimensions stay low-cardinality (no raw query text / request IDs as dimensions).
- **Corrective direction:** add an observability parity/contract test and confirm the metric names/dimensions match authority §19.
- **Dependencies:** BR-03.
- **Owner:** platform engineer + observability owner.

#### BR-14 [P2-SHOULD] Pin SDK with an intentional roll-forward policy
- **Statement:** The SDK pin MUST use a deliberate roll-forward policy that is documented.
- **Evidence:** `global.json` pins `10.0.401` with `rollForward: "disable"`, `allowPrerelease: false`. Authority/design require an "intentional roll-forward policy."
- **WHEN** a minor SDK patch is installed
- **THEN** the documented roll-forward policy governs build behavior without silent breakage.
- **Corrective direction:** choose `rollForward` (e.g., `latestPatch`) and document rationale.
- **Dependencies:** none.
- **Owner:** platform engineer.

### 4.4 P3 — Deferred (explicit decisions required)

#### BR-15 [P3-DEFERRED] Durable task store and MCP Tasks for long-running operations
- **Statement:** Long-running operations MUST eventually use durable task state (MCP Tasks) rather than holding HTTP requests open.
- **Evidence:** authority §15; current tools are synchronous filesystem operations. No task store exists (intentionally out of scope of the foundation change).
- **WHEN** a long-running capability is introduced
- **THEN** it is backed by a durable, multi-replica-compatible task store; until then, no long-running capability is exposed.
- **Corrective direction:** record an ADR; do not implement until a concrete long-running capability is approved.
- **Dependencies:** BR-06.
- **Owner:** principal architect.

#### BR-16 [P3-DEFERRED] Production identity provider and cloud deployment
- **Statement:** Production OAuth/OIDC identity provider, secret management, and cloud/Kubernetes deployment remain deferred but MUST be selected before any production exposure.
- **Evidence:** design.md open questions; ARCH-MCP-001 Slice A defers beyond the first slice.
- **WHEN** production deployment is planned
- **THEN** an approved ADR covers the identity provider, secret manager, and platform.
- **Corrective direction:** keep provider-neutral seams; decide via ADR when triggered.
- **Dependencies:** BR-07.
- **Owner:** principal architect + security reviewer.

#### BR-17 [P3-DEFERRED] Distributed/alternative storage backend
- **Statement:** A future durable/distributed backend (SQL, object store, etc.) MUST preserve the existing revision, idempotency, recovery, and audit semantics.
- **Evidence:** authority §8 and design.md trade-off notes.
- **WHEN** a database backend is introduced
- **THEN** canonical formats and recovery semantics remain compatible and migration is verifiable.
- **Corrective direction:** keep `Core.Storage` seams; decide via ADR when triggered.
- **Dependencies:** BR-06.
- **Owner:** principal architect.

---

## 5. Blockers and risks summary

| # | Risk / blocker | Severity | Linked requirement |
| --- | --- | --- | --- |
| 1 | Solution does not build (benchmarks reference deleted monolith) | P0 | BR-01 |
| 2 | CI targets deleted projects; will fail or test the wrong thing | P0 | BR-02 |
| 3 | Claimed horizontal scaling is unsafe over a process-local filesystem lock | P1 | BR-06 |
| 4 | Auth is a single static token, not pluggable JWT bearer | P1 | BR-07 |
| 5 | Rate limiting ignores tool/operation class | P1 | BR-08 |
| 6 | Verification layers (E2E empty, Contract thin) incomplete | P1 | BR-03, BR-04 |
| 7 | No container/deployment assets | P1 | BR-05 |
| 8 | Documentation and README stale vs. migrated structure | P2 | BR-10 |
| 9 | Warnings not enforced; existing NU1510 warnings | P1/P2 | BR-09 |
| 10 | Orphaned pre-migration folders and half-committed doc move | P2 | BR-11, BR-12 |

---

## 6. Recommended delivery sequencing (for implementation planners)

1. **BR-01** fix build (benchmarks) → restores green Release build.
2. **BR-09** enable warnings-as-errors + fix NU1510.
3. **BR-03 / BR-04 / BR-05** populate tests and add deploy assets.
4. **BR-02** rewire CI to the new solution and gates.
5. **BR-06** ADR on multi-replica safety (de-scope or coordinate) → update claims in BR-04/BR-05/BR-10.
6. **BR-07 / BR-08** auth and rate-limiting alignment.
7. **BR-10 / BR-11 / BR-12 / BR-13 / BR-14** docs, hygiene, observability parity, SDK pin.
8. **BR-15 / BR-16 / BR-17** record ADRs for deferred evolution (no code until triggered).

---

## 7. Traceability map

| Requirement | Source authority (§) | OpenSpec task | User story |
| --- | --- | --- | --- |
| BR-01 | — (build) | 9.6 | ARCH-MCP-001 AC-8 |
| BR-02 | 30 | 10.2 | AC-8 |
| BR-03 | 29 | 9.1–9.5 | AC-8 |
| BR-04 | 29, 31 | 9.5, 10.1 | AC-8 |
| BR-05 | 31 | 10.1 | AC-8 |
| BR-06 | 8, 31 | (design risk) | AC-8 |
| BR-07 | 10 | 8.3 | Slice A decision |
| BR-08 | 23 | 8.2 | — |
| BR-09 | 3 (robustness), 30 | — | AC-8 |
| BR-10 | 39.12 | 10.3 | DoD |
| BR-11 | 5 (structure) | 2.x cleanup | — |
| BR-12 | 5 | — | — |
| BR-13 | 19 | 4.3, 9.x | AC-7 |
| BR-14 | 1 (baseline) | 2.1 | — |
| BR-15 | 15 | — | — |
| BR-16 | 10, 33 | open question | Slice A (deferred) |
| BR-17 | 8 | — | — |

---

## 8. Definition of done for this enhancement scope

The scope is complete when:

- `dotnet restore AgentMemoryMCP.slnx && dotnet build AgentMemoryMCP.slnx -c Release` succeeds with zero errors/warnings (BR-01, BR-09).
- CI runs format → build → unit → architecture → integration → contract → security/dependency → container → applicable E2E, and fails on seeded regressions (BR-02).
- All five test layers contain real coverage, with environment-dependent evidence recorded honestly (BR-03, BR-04).
- `deploy/` assets build and start the host independently with probes and external config (BR-05).
- The horizontal-scaling claim is either verified or honestly de-scoped in an ADR and all docs (BR-06).
- Authentication supports a pluggable JWT bearer path with a local/CI fallback (BR-07).
- Rate limiting accounts for tool/operation class (BR-08).
- README and wiki reflect the migrated structure and run commands (BR-10).
- Deferred items (BR-15/16/17) each have an ADR or an explicit "not started" record.
