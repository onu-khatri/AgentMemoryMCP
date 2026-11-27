# Solution architecture

[Previous: Purpose](01-purpose-users-and-product-intent.md) | [Developer wiki](README.md) | [Next: Startup and configuration](03-startup-configuration-and-dependency-injection.md)

## Project structure

The modular project map and allowed dependency matrix are in [docs/architecture/project-map.md](../../docs/architecture/project-map.md). At a glance:

| Project | Responsibility |
| --- | --- |
| [AgentSession.MCP.Core](../../src/AgentSession.MCP.Core/) | Stable core: request context, errors, storage abstractions. |
| [AgentSession.MCP.Protocol](../../src/AgentSession.MCP.Protocol/) | MCP SDK adapter: pipeline, filters, capability catalog, validation and error mapping. |
| [AgentSession.MCP.Infrastructure](../../src/AgentSession.MCP.Infrastructure/) | Options binding, canonical storage, observability wiring. |
| [AgentSession.MCP.Session.Contracts](../../src/Modules/Session/AgentSession.MCP.Session.Contracts/) | Session contracts and models. |
| [AgentSession.MCP.Session](../../src/Modules/Session/AgentSession.MCP.Session/) | Session lifecycle, coordination, resume/checkpoint services. |
| [AgentSession.MCP.AgentMemory.Contracts](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory.Contracts/) | Memory contracts and `MemoryRecord`. |
| [AgentSession.MCP.AgentMemory](../../src/Modules/AgentMemory/AgentSession.MCP.AgentMemory/) | Canonical memory, curation, compaction, archive, semantic recall. |
| [AgentSession.MCP.AspNetIntelligence.Contracts](../../src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence.Contracts/) | ASP.NET intelligence capability contracts (Api/Schema/Service/Testing). |
| [AgentSession.MCP.AspNetIntelligence](../../src/Modules/AspNetIntelligence/AgentSession.MCP.AspNetIntelligence/) | ASP.NET intelligence module implementations. |
| [AgentSession.MCP.Hosting](../../src/Hosts/AgentSession.MCP.Hosting/) | Shared stdio hosting: launcher, options, rate limiter, readiness check. |
| [AgentSession.MCP.SessionHost](../../src/Hosts/AgentSession.MCP.SessionHost/) | Session stdio host exposing the six session tools. |
| [AgentSession.MCP.MemoryHost](../../src/Hosts/AgentSession.MCP.MemoryHost/) | Memory stdio host exposing the twenty `memory_*` tools. |
| [AgentSession.MCP.AspNetIntelligenceHost](../../src/Hosts/AgentSession.MCP.AspNetIntelligenceHost/) | ASP.NET intelligence stdio host exposing the forty-five tools. |
| [AgentSession.MCP.IntegrationTests](../../tests/AgentSession.MCP.IntegrationTests/) | Real stdio round-trip, storage, lock/coordinate, observability suites. |
| [AgentSession.MCP.ContractTests](../../tests/AgentSession.MCP.ContractTests/) | Frozen capability catalog and pipeline bounds. |
| [AgentSession.MCP.AspNetIntelligence.Tests](../../tests/AgentSession.MCP.AspNetIntelligence.Tests/) | ASP.NET intelligence module coverage. |
| [AgentSession.MCP.TestWorker](../../tests/AgentSession.MCP.TestWorker/) | Separate process for cross-process lock/crash scenarios. |

## Layered view

```mermaid
flowchart TB
    Host[MCP host or agent] --> Transport[ModelContextProtocol stdio transport]
    Transport --> Tools[SessionTools, AgentMemoryTools and AspNetIntelligenceTools]
    Tools --> Session[Session lifecycle, coordination and resume services]
    Tools --> Memory[CanonicalMemoryService and maintenance services]
    Tools --> AspNet[AspNetIntelligence Api/Schema/Service/Testing capabilities]
    Session --> Tx[ManagedTransactionStore]
    Memory --> Catalog[LearningCatalog]
    Memory --> Tx
    Memory --> Semantic[Ollama, VectorIndexCoordinator, VectorMigrationService]
    Semantic --> Qdrant[QdrantVectorIndex]
    Catalog --> Tx
    Tx --> Lock[RepositoryMutationLock]
    Tx --> Paths[ManagedStoragePathResolver]
    Tx --> Files[Canonical files and operation intents]
    Qdrant --> VectorData[Derived Qdrant data]
```

## Request lifecycle

```mermaid
sequenceDiagram
    participant C as MCP client
    participant T as Tool method
    participant S as Application service
    participant V as Validators/policy
    participant X as Transaction store
    participant F as Filesystem
    C->>T: typed tool call
    T->>S: request + CancellationToken
    S->>V: schema, bounds, IDs, content policy
    S->>X: read current state / commit mutations
    X->>X: acquire repository lock and recover intents
    X->>F: write durable intent
    X->>F: atomically apply files
    X->>F: write receipt, remove intent
    S-->>T: structured result
    T-->>C: structured MCP content
```

Tool classes translate validation and storage exceptions into stable MCP errors. Business behavior remains in services.

## Canonical versus derived state

Canonical state includes:

- session coordination metadata, artifacts and snapshot/checkpoint data;
- temp, short and long memory records;
- outcomes, events, archive manifests and transaction receipts;
- pending vector work and active migration metadata.

Derived state includes:

- sharded `LearningCatalog` indexes;
- Qdrant points and payload indexes;
- embedding vectors.

`LearningCatalog.RebuildAsync` reconstructs filesystem indexes from canonical records. `VectorMigrationService.MigrateAsync` reconstructs a compatible Qdrant collection. This makes vector-provider or database migration possible without losing source text and provenance.

## Deployment model

The production projects are three single-process .NET Generic Hosts with stdio transport (Session, Memory, ASP.NET intelligence). Each process binds one repository ID and central root and registers only its own tool surface. Singleton services share one configuration and one repository lock per process. Only the Memory host runs `MemoryMaintenanceService` and the semantic (embedding/Qdrant) services.

## Key source entry points

- [StdioHostLauncher.cs](../../src/Hosts/AgentSession.MCP.Hosting/StdioHostLauncher.cs) is the shared stdio composition root used by every host.
- [Program.cs](../../src/Hosts/AgentSession.MCP.SessionHost/Program.cs) composes the session host and registers `SessionTools`.
- [Program.cs](../../src/Hosts/AgentSession.MCP.MemoryHost/Program.cs) composes the memory host and registers `AgentMemoryTools`.
- [Program.cs](../../src/Hosts/AgentSession.MCP.AspNetIntelligenceHost/Program.cs) composes the ASP.NET intelligence host and registers `AspNetIntelligenceTools`.
- [SessionTools.cs](../../src/Hosts/AgentSession.MCP.SessionHost/SessionTools.cs) exposes the six session tools.
- [AgentMemoryTools.cs](../../src/Hosts/AgentSession.MCP.MemoryHost/AgentMemoryTools.cs) exposes the twenty memory tools.
- [AspNetIntelligenceTools.cs](../../src/Hosts/AgentSession.MCP.AspNetIntelligenceHost/AspNetIntelligenceTools.cs) exposes the forty-five ASP.NET intelligence tools.
- [ProtocolRegistration.cs](../../src/AgentSession.MCP.Protocol/Registration/ProtocolRegistration.cs) implements `AddProtocolCore`, registering the pipeline, filters, capability catalog and validation.
- [InfrastructureServiceCollectionExtensions.cs](../../src/AgentSession.MCP.Infrastructure/DependencyInjection/InfrastructureServiceCollectionExtensions.cs) registers storage/configuration services.

