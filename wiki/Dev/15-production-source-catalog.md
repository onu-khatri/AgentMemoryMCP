# Production source catalog

[Previous: Testing](14-testing-and-acceptance.md) | [Developer wiki](README.md) | [Next: Test and operations catalog](16-test-and-operations-source-catalog.md)

> **Note:** the modular project layout is authoritative in [docs/architecture/project-map.md](../../docs/architecture/project-map.md). Hosts live under `src/Hosts/`, modules under `src/Modules/`, and shared protocol/storage under `src/AgentSession.MCP.Protocol/` and `src/AgentSession.MCP.Infrastructure/`. The file-level links below are navigation hints; use the project map for current locations.

This catalog identifies the responsibility of every production source area. Open the linked file, then use the named classes and methods as navigation anchors.

## Process and package

| File | Key code | Responsibility |
| --- | --- | --- |
| [Program.cs](../../src/Hosts/AgentSession.MCP.SessionHost/Program.cs) | top-level program | Generic Host stdio bootstrap; registers `SessionTools` and `AddProtocolCore` |
| [Program.cs](../../src/Hosts/AgentSession.MCP.MemoryHost/Program.cs) | top-level program | Generic Host stdio bootstrap; registers `AgentMemoryTools` and `AddProtocolCore` |
| [Program.cs](../../src/Hosts/AgentSession.MCP.AspNetIntelligenceHost/Program.cs) | top-level program | Generic Host stdio bootstrap; registers `AspNetIntelligenceTools` and `AddProtocolCore` |
| [StdioHostLauncher.cs](../../src/Hosts/AgentSession.MCP.Hosting/StdioHostLauncher.cs) | `RunAsync` | Shared composition root: options, rate limiter, readiness check, stdio transport |

## Tool layer

| File | Class/methods | Responsibility |
| --- | --- | --- |
| [SessionTools.cs](../../src/Hosts/AgentSession.MCP.SessionHost/SessionTools.cs) | `SessionTools`, six snake_case methods | MCP metadata/descriptions and exception translation for session tools |
| [AgentMemoryTools.cs](../../src/Hosts/AgentSession.MCP.MemoryHost/AgentMemoryTools.cs) | `AgentMemoryTools`, twenty snake_case methods | MCP metadata/descriptions and exception translation for learning tools |
| [AspNetIntelligenceTools*.cs](../../src/Hosts/AgentSession.MCP.AspNetIntelligenceHost/AspNetIntelligenceTools.cs) | `AspNetIntelligenceTools`, forty-five methods; partial `.Api/.Schema/.Service/.Testing` | MCP metadata/descriptions and exception translation for ASP.NET intelligence tools |

## Configuration and options

| File | Class/methods | Responsibility |
| --- | --- | --- |
| [AgentMemoryServiceCollectionExtensions.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/DependencyInjection/AgentMemoryServiceCollectionExtensions.cs) | `AddAgentMemoryModule`, validation helpers | Bind/validate memory options and construct the memory service graph |
| [SystemStorageOptions.cs](../../src/AgentSession.MCP.Infrastructure/Configuration/SystemStorageOptions.cs) | `SystemStorageOptions` | Central root default |
| [RepositoryOptions.cs](../../src/AgentSession.MCP.Infrastructure/Configuration/RepositoryOptions.cs) | `RepositoryOptions` | Required stable repository identity |
| [SessionCoordinationOptions.cs](../../src/Modules/Session/AgentSession.MCP.Session/Configuration/SessionCoordinationOptions.cs) | `SessionCoordinationOptions` | Claim and snapshot lifetimes |
| [MemoryPolicyOptions.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Options/MemoryPolicyOptions.cs) | memory, limits, embedding, Ollama and Qdrant option classes | Retention, bounds and dependency configuration |

## Session contracts and models

| File | Types | Responsibility |
| --- | --- | --- |
| [SessionResumeRequests.cs](../../src/Modules/Session/AgentSession.MCP.Session.Contracts/Contracts/Requests/SessionResumeRequests.cs) | activation/list/resume/checkpoint requests and simple results | Session lifecycle wire contracts |
| [SessionCoordinationRequests.cs](../../src/Modules/Session/AgentSession.MCP.Session.Contracts/Contracts/Requests/SessionCoordinationRequests.cs) | `UpdateSessionArtifactsRequest`, `SessionArtifactUpdate` | Atomic artifact batch contract |
| [CoordinateTaskRequest.cs](../../src/Modules/Session/AgentSession.MCP.Session.Contracts/Contracts/Requests/CoordinateTaskRequest.cs) | `CoordinateTaskRequest` | All task actions in one typed contract |
| [SharedSessionArtifact.cs](../../src/Modules/Session/AgentSession.MCP.Session.Contracts/Models/SharedSessionArtifact.cs) | `SharedSessionArtifact` | Versioned artifact record |
| [SessionWorkingContext.cs](../../src/Modules/Session/AgentSession.MCP.Session.Contracts/Models/SessionWorkingContext.cs) | `SessionWorkingContext` | Reserved typed context fields |
| [SessionCoordination.cs](../../src/Modules/Session/AgentSession.MCP.Session.Contracts/Models/SessionCoordination.cs) | artifact/task enums, `SessionChange`, `AgentCheckpoint` | Shared coordination vocabulary |
| [CoordinatedTask.cs](../../src/Modules/Session/AgentSession.MCP.Session.Contracts/Models/CoordinatedTask.cs) | `CoordinatedTask` | Persisted task, lease and evidence state |
| [SessionCoordinationMetadata.cs](../../src/Modules/Session/AgentSession.MCP.Session.Contracts/Models/SessionCoordinationMetadata.cs) | `SessionCoordinationMetadata` | Session root metadata |

## Memory contracts and models

| File | Types | Responsibility |
| --- | --- | --- |
| [RememberMemoryRequest.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory.Contracts/Contracts/Requests/RememberMemoryRequest.cs) | `RememberMemoryRequest` | Canonical creation fields and provenance |
| [MemoryRequests.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory.Contracts/Contracts/Requests/MemoryRequests.cs) | get/update/archive/compaction/outcome/lifecycle/review requests | Main mutation and read contracts |
| [MemoryOperationsRequests.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory.Contracts/Contracts/Requests/MemoryOperationsRequests.cs) | event, reindex and status contracts | Operations/health wire contracts |
| [MemoryWriteResult.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory.Contracts/Contracts/Requests/MemoryWriteResult.cs) | `MemoryWriteResult` | Common mutation response |
| [RecallMemoryRequest.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory.Contracts/Contracts/Responses/RecallMemoryRequest.cs) | `RecallMemoryRequest` | Unified search/filter contract |
| [RecallMemoryResult.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory.Contracts/Contracts/Responses/RecallMemoryResult.cs) | `RecallMemoryResult` | Search results, mode and health reasons |
| [MemoryReadResult.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory.Contracts/Contracts/Responses/MemoryReadResult.cs) | `MemoryReadResult` | Exact record availability result |
| [ArchiveMemoryResult.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory.Contracts/Contracts/Responses/ArchiveMemoryResult.cs) | `ArchiveMemoryResult` | Verified archive outcome |
| [CleanupMemoryResult.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory.Contracts/Contracts/Responses/CleanupMemoryResult.cs) | `CleanupMemoryResult` | Maintenance counts |
| [MemoryRecord.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory.Contracts/Models/Memory/MemoryRecord.cs) | tiers/states/outcomes/relationships and `MemoryRecord` | Canonical learning aggregate |
| [MemoryProvenance.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory.Contracts/Models/Memory/MemoryProvenance.cs) | provenance model | Immutable origin and action history |
| [MemoryOutcome.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory.Contracts/Models/Memory/MemoryOutcome.cs) | outcome and confirmation models | Evidence-backed experience |
| [MemoryEvent.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory.Contracts/Models/Memory/MemoryEvent.cs) | event and journal metadata | Sanitized append-oriented audit/observation events |
| [CompactionDetails.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory.Contracts/Models/Memory/CompactionDetails.cs) | compaction kind/details/coverage | Traceable compact representations |
| [EmbeddingMetadata.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory.Contracts/Models/Memory/EmbeddingMetadata.cs) | embedding metadata | Provider/model/version/dimension identity on records |
| [VectorPendingWork.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Models/Memory/VectorPendingWork.cs) | pending vector work | Durable retry/backoff state |
| [VectorMigration.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Models/Memory/VectorMigration.cs) | active collection and migration intent models | Crash-safe collection migration |

## Storage and validation services

| File | Class/methods | Responsibility |
| --- | --- | --- |
| [ManagedStoragePaths.cs](../../src/AgentSession.MCP.Infrastructure/Storage/ManagedStoragePaths.cs) | `ManagedStoragePaths` | Derive configured roots once |
| [ManagedStoragePathResolver.cs](../../src/AgentSession.MCP.Infrastructure/Storage/ManagedStoragePathResolver.cs) | `SessionFile`, `LearningFile`, `ApprovalFile`, `RequireIdentifier` | Safe operation-time path resolution |
| [RepositoryMutationLock.cs](../../src/AgentSession.MCP.Infrastructure/Storage/RepositoryMutationLock.cs) | `AcquireAsync` | In-process and cross-process repository lease |
| [SystemFileSystem.cs](../../src/AgentSession.MCP.Infrastructure/Storage/SystemFileSystem.cs) | atomic text/byte/write methods | Durable single-file staging and replace |
| [ManagedTransactionStore.cs](../../src/AgentSession.MCP.Infrastructure/Storage/ManagedTransactionStore.cs) | read/scan/commit/recover/apply methods | Locked roll-forward multi-file transaction engine |
| [LearningCatalog.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Services/LearningCatalog.cs) | `ReadAsync`, `RebuildAsync`, `EntryFor`, `FileFor`, `Update` | Sharded derived canonical index and layout mapping |
| [MemoryJson.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Services/MemoryJson.cs) | `Options`, `SchemaFor` | Strict shared JSON and schema generation |
| [MemoryRequestValidator.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Services/MemoryRequestValidator.cs) | validation methods | Serialized byte/depth/batch bounds and content policy |
| [MemoryRecordValidator.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Services/MemoryRecordValidator.cs) | `Validate` | Persisted aggregate invariants |
| [MemoryContentPolicy.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Services/MemoryContentPolicy.cs) | `Validate`, recursive inspectors | Secret-pattern rejection |
| [IMemoryContentPolicy.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Interfaces/IMemoryContentPolicy.cs) | interface | Injectable content-policy boundary |
| [MemoryClaimHash.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Services/MemoryClaimHash.cs) | `Content`, `Scope` | Normalized deduplication hashes |
| [OperatorGrantVerifier.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Services/OperatorGrantVerifier.cs) | `Require` | External revision/action-scoped authorization |
| [NameSanitizer.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/) | `IsSafePathSegment` | Stable lowercase identifier grammar |
| [ValidationException.cs](../../src/AgentSession.MCP.Core/Errors/ValidationException.cs) | `ValidationException` | Domain error plus stable code |

## Session services

| File | Class/methods | Responsibility |
| --- | --- | --- |
| [SharedSessionLifecycleService.cs](../../src/Modules/Session/AgentSession.MCP.Session/Lifecycle/SharedSessionLifecycleService.cs) | `ActivateAsync`, `ListAsync` | Session creation/activation and bounded discovery |
| [SessionCoordinationService.cs](../../src/Modules/Session/AgentSession.MCP.Session/Coordination/SessionCoordinationService.cs) | `UpdateArtifactsAsync`, `CoordinateAsync`, `CoordinateCoreAsync` | Artifact concurrency and task state machine |
| [SessionResumeService.cs](../../src/Modules/Session/AgentSession.MCP.Session/Resume/SessionResumeService.cs) | `ResumeAsync`, `CheckpointAsync`, chunk helpers | Consistent snapshots, pagination and acknowledgement |

## Canonical learning service

`CanonicalMemoryService` is split by concern but compiled as one partial class:

| File | Main methods |
| --- | --- |
| [CanonicalMemoryService.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Services/CanonicalMemoryService.cs) | remember, get, temp update, cleanup, maintenance, canonical read/commit helpers |
| [CanonicalMemoryService.Status.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Services/CanonicalMemoryService.Status.cs) | status snapshot counting |
| [CanonicalMemoryService.Curation.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Services/CanonicalMemoryService.Curation.cs) | recall, review, promote, delete, supersede and retire |
| [CanonicalMemoryService.Compaction.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Services/CanonicalMemoryService.Compaction.cs) | prepare, commit and one-call compaction |
| [CanonicalMemoryService.Archive.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Services/CanonicalMemoryService.Archive.cs) | gzip archive construction, verification and archived reads |
| [CanonicalMemoryService.Events.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Services/CanonicalMemoryService.Events.cs) | authoritative event append and caller observation events |
| [CanonicalMemoryService.Outcomes.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Services/CanonicalMemoryService.Outcomes.cs) | outcomes, independence and confidence |

## Semantic and maintenance services

| File | Main classes/methods | Responsibility |
| --- | --- | --- |
| [EmbeddingProjection.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Services/EmbeddingProjection.cs) | projection, fingerprint, collection naming | Stable embedding identity |
| [OllamaEmbeddingClient.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Services/OllamaEmbeddingClient.cs) | identity and batch embed | Strict local provider adapter |
| [QdrantVectorIndex.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Services/QdrantVectorIndex.cs) | readiness, collection, upsert, state, delete, alias, search | Rebuildable repository-filtered vector index |
| [VectorIndexCoordinator.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Services/VectorIndexCoordinator.cs) | reconcile, process pending, defer | Canonical/vector convergence |
| [VectorMigrationService.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Services/VectorMigrationService.cs) | active identity, migrate, recover, verify, finalize | Versioned collection rebuild and alias switch |
| [MemoryReindexService.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Services/MemoryReindexService.cs) | `ReindexAsync` | Scope dispatcher and metrics |
| [MemoryMaintenanceService.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Services/MemoryMaintenanceService.cs) | worker, state and snapshot | Bounded periodic maintenance |
| [MemoryStatusService.cs](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/Services/MemoryStatusService.cs) | `GetAsync` | Aggregate safe operational health |

