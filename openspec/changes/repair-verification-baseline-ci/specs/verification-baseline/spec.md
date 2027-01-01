## Purpose

Keep the repository's own verification chain truthful: every verification entry point resolves the solution, host binaries, fixtures and script inputs that the repository actually ships, executes every test project, and reports failures only for real behaviour. This capability governs the repository-level gates (build, architecture checks, compatibility checks, CI, verification scripts) rather than product behaviour.

## ADDED Requirements

### Requirement: Verification entries resolve shipped repository identities

Every repository verification entry point (the CI workflow, the integration process harness, the architecture checks and the verification scripts) SHALL resolve the solution file name, host binary names and repository markers that the repository actually ships, and SHALL fail immediately with a message naming the missing path when a required artifact is absent, instead of failing later inside a process launch or a timeout.

#### Scenario: Solution file name is resolved

- **WHEN** any verification entry restores, formats, builds or lists packages for the solution
- **THEN** it names the solution file that exists in the repository root, and no verification entry references the retired `AgentMemoryMCP.slnx` name as an executable path

#### Scenario: Launched host binary is the one the build copies

- **WHEN** the integration process harness starts the host process used by the process-level tests
- **THEN** the runtime configuration, dependency file and assembly it launches are the files the test build actually copies, and the launch precondition reports the expected path and the copied contents when that assembly is missing

#### Scenario: Repository root is located by the current marker

- **WHEN** a checked-in fixture consumer looks for the repository root
- **THEN** it accepts the current solution file name, keeps the legacy name as a fallback, and fails with a message naming the expected marker and the fixture directory when neither is found

### Requirement: CI executes every test project and publishes coverage

The CI workflow SHALL restore and build the solution with the .NET SDK version the repository pins, SHALL execute every test project in the solution on each push and pull request, SHALL publish one test-results artifact glob per executed test project, and SHALL collect code coverage for every test project and publish it without enforcing a coverage threshold. Tests gated on external services that are not started SHALL be reported as skipped, never as passed.

#### Scenario: All test projects are executed

- **WHEN** the verification job runs
- **THEN** every test project present in the solution builds and runs, including the ASP.NET intelligence and database-query test project that the workflow previously omitted

#### Scenario: Coverage is reported without a threshold

- **WHEN** the verification job completes its test steps
- **THEN** coverage output for each test project is published as a build artifact and the job outcome does not depend on a coverage percentage

#### Scenario: Live-gated tests stay skipped

- **WHEN** the verification job runs without external Qdrant, Ollama or collector services
- **THEN** the tests gated on those services are reported as skipped and the run reports zero failed tests

### Requirement: CI references only artifacts that exist

The CI workflow SHALL NOT contain an executable step, publish target, or required artifact upload glob that references an artifact the repository does not contain. A step deferred until a later change SHALL be removed and SHALL be marked with a comment naming the change that will re-add it, and artifact upload globs SHALL cover only files the workflow produces.

#### Scenario: Deferred steps are commented, not executed

- **WHEN** the CI workflow is inspected for end-to-end test, standalone host publish, or container build references
- **THEN** every remaining occurrence is a comment that names the change that will re-add it, and no executable command or required upload glob references those artifacts

#### Scenario: Workflow paths resolve

- **WHEN** the verification job starts from a clean checkout
- **THEN** the restore, format check, build, test, package scan and artifact upload paths all resolve to files or globs that the run produces

### Requirement: Architecture policy matches the real project graph

The architecture checks SHALL accept exactly the project, package and assembly references that the shipped projects and their compiled assemblies declare, SHALL reject any additional edge, SHALL derive their expected project sets, target assemblies and build output paths from the solution and the test build instead of hard-coded counts, literal target-framework paths or fixed assembly lists, and SHALL allow a module-to-module implementation reference only as an explicitly documented exception recorded in both the architecture policy and the architecture documentation.

#### Scenario: Real project graph is accepted

- **WHEN** the architecture checks evaluate the shipped solution and its compiled assemblies
- **THEN** they report no violations, and the violations reported elsewhere name the solution file the repository ships

#### Scenario: Unapproved edge is still rejected

- **WHEN** a project gains a reference to a host, protocol, infrastructure, provider or other unapproved assembly
- **THEN** the architecture checks report a violation, and the exception granted to one documented module pair does not widen the allowed set for any other pair

#### Scenario: Forbidden-type scan covers every contracts assembly

- **WHEN** the forbidden-type scan runs
- **THEN** it inspects the platform core and every module contracts assembly, using assembly paths derived from the build rather than a hard-coded target-framework string

### Requirement: Observability asset ownership is validated against central package versions

The observability asset ownership check SHALL compare the declared source package version with the repository's central package version pin, SHALL fail when the declared observability assets drift or are missing an ownership declaration, and SHALL fail when a pinned observability package is not referenced by any production project.

#### Scenario: Matching pin passes

- **WHEN** the declared source package version equals the centrally pinned observability package versions and every declared asset is present with its ownership
- **THEN** the check exits successfully and reports the declared package version, policy and asset counts

#### Scenario: Version mismatch or orphan pin fails

- **WHEN** the declared version differs from the central pin, or an observability package is pinned but not referenced by any production project
- **THEN** the check fails with a message naming the declared and actual versions

### Requirement: Unrunnable verification scripts are retired

A verification or evidence script that targets removed projects, removed paths, or a retired single-host layout SHALL be removed from the repository instead of being kept in a state where it cannot run.

#### Scenario: Retired baseline capture script is gone

- **WHEN** the scripts directory is inspected after the change
- **THEN** no script references the retired standalone stdio host project, its package manifest, or the retired solution file name
