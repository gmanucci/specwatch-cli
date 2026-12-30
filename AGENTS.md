# SpecWatch — Agent Harness and Implementation Specification

> **Agents: read this file first.** This harness is the source of truth for project
> direction, architecture, sprint planning, and implementation constraints. Before
> making any implementation changes, read this document in full and follow the
> [Agent Operating Rules](#5-agent-operating-rules).

## 1. Product Name

**SpecWatch**

## 2. Tagline

**SpecWatch keeps generated API clients in sync with OpenAPI contracts.**

## 3. Product Summary

SpecWatch is a Dependabot-like automation tool for OpenAPI-driven client generation.

It watches configured OpenAPI specifications from local files or remote URLs, detects meaningful changes, regenerates client code using configured generators, validates the result, and opens or updates pull requests with the changes.

The initial focus is **.NET client generation** and **Azure DevOps Pipelines**, with an architecture that can later support additional languages and ecosystems such as:

- TypeScript
- Java
- Python
- Go
- GitHub Actions
- GitLab CI
- Bitbucket Pipelines

SpecWatch should be modular and extensible. The core engine should understand OpenAPI sources, change detection, generation orchestration, and reporting. Platform-specific behavior such as creating Azure DevOps pull requests should be isolated behind provider abstractions.

## 3.1 Product Boundaries

SpecWatch has three separate parts:

| Part | Location | Role |
|---|---|---|
| Command line tool | `src/`, `tests/`, `SpecWatch.sln` | Free and open source (MIT). Fetch, compare, generate, validate. Knows nothing about CI systems, pull requests or the other two parts. |
| Claude plugin | `plugins/specwatch` | Free. Interactive, on-demand generation in the user's working tree. |
| Agent | `gmanucci/specwatch-agent` | Commercial. Scheduled, unattended updates through pull requests. |

Rules:

1. The plugin and the agent never depend on each other. Both use only the CLI and
   its public contract: `specwatch.yml`, commands, exit codes and the JSON report.
2. The plugin does not schedule work, push branches or open pull requests.
3. Anything specific to a future hosted service (accounts, billing, tenancy) stays
   out of the command line tool and the plugin.
4. This repository contains no agent code, and the agent never references this code.
5. CI templates and scaffolding belong to the agent, not the command line tool.

---

# 4. Core Goals

## 4.1 Primary Goals

SpecWatch must:

1. Read a manifest file describing watched OpenAPI APIs.
2. Support OpenAPI specs from:
   - local repository files
   - remote HTTP/HTTPS URLs
3. Support per-source authentication for protected OpenAPI documents.
4. Compare the current known spec against the latest fetched spec.
5. Detect whether the spec has changed.
6. Regenerate the configured API client when needed.
7. Support .NET client generation initially.
8. Support multiple generators, starting with:
   - Kiota
   - NSwag
   - Refitter
   - OpenAPI Generator
   - svcutil (SOAP)
9. Run validation commands after generation.
10. Produce a structured update report.
11. Support Azure DevOps Pipelines as the first CI/CD target.
12. Be designed to later support TypeScript and Java client generation.
13. Be designed to later support GitHub Actions.

## 4.2 Non-Goals for Initial Sprints

The initial implementation does **not** need to:

1. Host a server.
2. Provide a web dashboard.
3. Store state in a database.
4. Automatically merge PRs.
5. Perform full semantic OpenAPI breaking-change analysis.
6. Support every OpenAPI generator immediately.
7. Support every CI system immediately.
8. Generate production runtime secrets.
9. Modify application business logic.
10. Replace existing API gateway or contract testing systems.

---

# 5. Agent Operating Rules

Every agent session working on SpecWatch must follow these rules.

## 5.1 Mandatory Harness Reading

Before making any implementation changes, the agent must read this harness file.

Recommended location:

```text
AGENTS.md
```

The agent must treat this harness as the source of truth for project direction, architecture, sprint planning, and implementation constraints.

## 5.2 Sprint-Based Development

SpecWatch must be implemented incrementally through sprints.

Each new agent session must:

1. Read this harness.
2. Read the current sprint history.
3. Identify the next incomplete sprint.
4. Work only on the selected sprint unless explicitly instructed otherwise.
5. Update the harness after implementation.
6. Add a new session entry describing:
   - what was implemented
   - what files changed
   - what tests were added
   - what remains incomplete
   - suggested next sprint

## 5.3 Harness Update Requirement

After every implementation session, the agent must update this document.

The update must include:

1. A new entry under **Session History**.
2. Any completed sprint tasks checked off.
3. Any changed architectural decisions.
4. Any new commands needed to build, test, or run the project.
5. Any known limitations or follow-up work.

## 5.4 No Silent Scope Expansion

The agent must not silently expand scope.

If a sprint says to implement manifest parsing, the agent should not also implement Azure DevOps PR creation unless the sprint explicitly says so.

## 5.5 Prefer Small, Reviewable Changes

Each session should produce focused changes that can be reviewed independently.

## 5.6 Generated Code Rule

SpecWatch may generate client code in target projects, but SpecWatch’s own generated fixtures or sample output must be clearly separated from source code.

Recommended paths:

```text
/test-fixtures/generated/
.samples/generated/
```

## 5.7 Secrets Rule

No secrets may be committed.

Configuration files may reference environment variable names or secret variable names, but must not contain secret values.

Allowed:

```yaml
tokenVariable: PAYMENTS_OPENAPI_TOKEN
```

Not allowed:

```yaml
token: ******
```

---

# 6. Recommended Repository Structure

Initial repository structure:

```text
/
  AGENTS.md
  README.md
  LICENSE
  .gitignore
  SpecWatch.sln

  src/
    SpecWatch.Cli/
      SpecWatch.Cli.csproj
      Program.cs

    SpecWatch.Core/
      SpecWatch.Core.csproj

      Configuration/
        SpecWatchManifest.cs
        ApiWatchDefinition.cs
        SourceDefinition.cs
        SourceAuthDefinition.cs
        GenerationDefinition.cs
        ValidationDefinition.cs

      Sources/
        IOpenApiSource.cs
        LocalFileOpenApiSource.cs
        HttpOpenApiSource.cs
        OpenApiSourceFactory.cs

      Bundling/
        SpecBundler.cs
        OpenApiBundler.cs
        WsdlBundler.cs
        SpecSnapshot.cs

      ChangeDetection/
        ISpecChangeDetector.cs
        HashSpecChangeDetector.cs
        NormalizedHashSpecChangeDetector.cs
        SpecChangeResult.cs

      Generation/
        IClientGenerator.cs
        ClientGeneratorFactory.cs
        GeneratorResult.cs
        KiotaClientGenerator.cs
        NSwagClientGenerator.cs
        RefitterClientGenerator.cs
        OpenApiGeneratorClientGenerator.cs
        SvcutilClientGenerator.cs

      Execution/
        ICommandRunner.cs
        ProcessCommandRunner.cs
        CommandResult.cs

      Reporting/
        UpdateReport.cs
        ApiUpdateResult.cs
        ReportWriter.cs

      Pipeline/
        SpecWatchRunner.cs
        SpecWatchRunOptions.cs

  tests/
    SpecWatch.Core.Tests/
      SpecWatch.Core.Tests.csproj

    SpecWatch.Cli.Tests/
      SpecWatch.Cli.Tests.csproj

  plugins/
    specwatch/

  docs/
    manifest.md
    azure-devops.md
    generators.md
    auth.md
    roadmap.md
```

---

# 7. Core Concepts

## 7.1 Manifest

SpecWatch is driven by a manifest file.

Default manifest filename:

```text
specwatch.yml
```

Alternative supported filenames later:

```text
specwatch.yaml
.specwatch.yml
.specwatch.yaml
```

The manifest describes:

1. Which APIs to watch.
2. Where their OpenAPI specs are located.
3. How to authenticate when fetching specs.
4. Where local snapshots are stored.
5. Which generator to use.
6. Where generated clients are written.
7. Which commands to run after generation.
8. PR metadata.

## 7.2 API Watch

An API watch is one configured OpenAPI dependency.

Example:

```yaml
apis:
  - name: payments
    source:
      type: url
      url: https://payments.example.com/openapi.json
      auth:
        type: bearer
        tokenVariable: PAYMENTS_OPENAPI_TOKEN

    snapshot:
      path: openapi/payments.openapi.json

    client:
      language: csharp
      generator: kiota
      output: src/Clients/Payments
      namespace: Contoso.Clients.Payments
      className: PaymentsClient

    runtimeAuth:
      type: oauth2-client-credentials
      tokenUrl: https://login.example.com/oauth2/token
      clientIdVariable: PAYMENTS_CLIENT_ID
      clientSecretVariable: PAYMENTS_CLIENT_SECRET
      scopes:
        - payments.read
        - payments.write

    validation:
      commands:
        - dotnet build
        - dotnet test
```

## 7.3 Snapshot

A snapshot is the local pinned copy of the OpenAPI document.

SpecWatch compares the latest fetched spec against the snapshot.

If changed, the snapshot is updated and client code is regenerated.

Example snapshot path:

```text
openapi/payments.openapi.json
```

A spec can reference other files. `SpecBundler` collects them when fetching:

- **OpenAPI:** external `$ref`s are merged into one JSON document, because generators
  resolve them inconsistently (Kiota can silently generate untyped code). A spec
  without external references is stored byte for byte.
- **WSDL:** imported WSDL and XSD files are stored flat, as `{snapshot}.ref.{name}`,
  and the import locations are rewritten to match.

References are followed only on the spec's own origin, or inside the manifest's or
spec's folder for local files. Others produce a warning in the output and the report's
`warnings`, and are not tracked. Credentials are only sent to the configured origin.

## 7.4 Source Authentication

Source authentication is used only to fetch the OpenAPI document.

Supported initial source auth types:

```yaml
auth:
  type: anonymous
```

```yaml
auth:
  type: bearer
  tokenVariable: PAYMENTS_OPENAPI_TOKEN
```

```yaml
auth:
  type: header
  name: X-API-Key
  valueVariable: INVENTORY_OPENAPI_KEY
```

```yaml
auth:
  type: basic
  usernameVariable: PARTNER_OPENAPI_USERNAME
  passwordVariable: PARTNER_OPENAPI_PASSWORD
```

## 7.5 Runtime Authentication

Runtime authentication is the authentication method expected by the generated client at application runtime.

SpecWatch should not store secret values.

Initial runtime auth types:

```yaml
runtimeAuth:
  type: anonymous
```

```yaml
runtimeAuth:
  type: api-key-header
  headerName: X-API-Key
  valueVariable: INVENTORY_API_KEY
```

```yaml
runtimeAuth:
  type: bearer-static
  tokenVariable: PARTNER_API_TOKEN
```

```yaml
runtimeAuth:
  type: oauth2-client-credentials
  tokenUrl: https://login.example.com/oauth2/token
  clientIdVariable: PAYMENTS_CLIENT_ID
  clientSecretVariable: PAYMENTS_CLIENT_SECRET
  scopes:
    - payments.read
```

```yaml
runtimeAuth:
  type: basic
  usernameVariable: PARTNER_USERNAME
  passwordVariable: PARTNER_PASSWORD
```

Runtime auth generation should initially be documented and later implemented as generated DI helpers.

---

# 8. Manifest Specification

## 8.1 Minimal Manifest

```yaml
version: 1

apis:
  - name: payments
    source:
      type: url
      url: https://payments.example.com/openapi.json

    snapshot:
      path: openapi/payments.openapi.json

    client:
      language: csharp
      generator: kiota
      output: src/Clients/Payments
      namespace: Contoso.Clients.Payments
      className: PaymentsClient
```

## 8.2 Full Manifest Example

```yaml
version: 1

settings:
  changeDetection:
    mode: hash

  pullRequest:
    mode: single
    branchPrefix: chore/specwatch
    title: "chore: update generated OpenAPI clients"
    labels:
      - dependencies
      - openapi
      - generated-client

  validation:
    failOnValidationError: true

apis:
  - name: payments
    enabled: true

    source:
      type: url
      url: https://payments.example.com/openapi.json
      auth:
        type: bearer
        tokenVariable: PAYMENTS_OPENAPI_TOKEN

    snapshot:
      path: openapi/payments.openapi.json

    client:
      language: csharp
      generator: kiota
      output: src/Clients/Payments
      namespace: Contoso.Clients.Payments
      className: PaymentsClient
      cleanOutput: true
      additionalArguments:
        - "--structured-mime-types"
        - "application/json"

    runtimeAuth:
      type: oauth2-client-credentials
      tokenUrl: https://login.example.com/oauth2/token
      clientIdVariable: PAYMENTS_CLIENT_ID
      clientSecretVariable: PAYMENTS_CLIENT_SECRET
      scopes:
        - payments.read
        - payments.write

    validation:
      commands:
        - dotnet build
        - dotnet test

  - name: inventory
    enabled: true

    source:
      type: file
      path: external-specs/inventory.openapi.json

    snapshot:
      path: openapi/inventory.openapi.json

    client:
      language: csharp
      generator: nswag
      output: src/Clients/Inventory/InventoryClient.cs
      namespace: Contoso.Clients.Inventory
      cleanOutput: false

    runtimeAuth:
      type: api-key-header
      headerName: X-API-Key
      valueVariable: INVENTORY_API_KEY
```

---

# 9. CLI Design

Initial executable:

```text
specwatch
```

## 9.1 Commands

### Validate Manifest

```bash
specwatch validate --manifest specwatch.yml
```

Responsibilities:

1. Parse manifest.
2. Validate schema.
3. Validate required fields.
4. Validate supported generator values.
5. Validate supported language values.
6. Validate path collisions.
7. Print useful errors.

### Check for Changes

```bash
specwatch check --manifest specwatch.yml
```

Responsibilities:

1. Fetch all configured specs.
2. Compare with snapshots.
3. Produce report.
4. Do not modify generated clients.
5. Return:
   - exit code `0` if no changes
   - exit code `2` if changes found
   - exit code `1` on error

### Update Clients

```bash
specwatch update --manifest specwatch.yml
```

Responsibilities:

1. Fetch specs.
2. Compare with snapshots.
3. Update changed snapshots.
4. Regenerate changed clients.
5. Run validation commands if configured.
6. Write report.

### Print Version

```bash
specwatch --version
```

---

# 10. Exit Codes

SpecWatch should use predictable exit codes.

```text
0 = success, no changes or completed update
1 = general error
2 = changes detected in check mode
3 = manifest validation failed
4 = source fetch failed
5 = generation failed
6 = validation command failed
```

---

# 11. Change Detection

## 11.1 Sprint 1 Mode: Raw Hash

Initial change detection should use raw file hash.

Algorithm:

```text
fetch latest spec
if snapshot does not exist:
    changed = true
else:
    compare SHA256 of latest spec with SHA256 of snapshot
```

When referenced files are stored with the snapshot, the hash covers their names and content too.

## 11.2 Future Mode: Normalized Hash

Future normalized mode should:

1. Parse JSON or YAML.
2. Convert YAML to JSON.
3. Sort object keys.
4. Remove insignificant formatting differences.
5. Hash normalized content.

## 11.3 Future Mode: Semantic OpenAPI Diff

Future semantic mode should categorize:

1. breaking changes
2. non-breaking changes
3. documentation-only changes
4. schema additions
5. endpoint additions
6. endpoint removals

---

# 12. Client Generation Architecture

## 12.1 Interface

```csharp
public interface IClientGenerator
{
    string Name { get; }

    Task<GeneratorResult> GenerateAsync(
        ApiWatchDefinition api,
        CancellationToken cancellationToken);
}
```

## 12.2 Generator Result

```csharp
public sealed class GeneratorResult
{
    public bool Success { get; init; }

    public string GeneratorName { get; init; } = "";

    public string ApiName { get; init; } = "";

    public IReadOnlyList<string> ChangedFiles { get; init; } = [];

    public string? StandardOutput { get; init; }

    public string? StandardError { get; init; }

    public int ExitCode { get; init; }
}
```

## 12.3 Supported Initial Generators

### Kiota

Manifest:

```yaml
client:
  language: csharp
  generator: kiota
  output: src/Clients/Payments
  namespace: Contoso.Clients.Payments
  className: PaymentsClient
```

Command shape:

```bash
kiota generate \
  --openapi openapi/payments.openapi.json \
  --language CSharp \
  --class-name PaymentsClient \
  --namespace-name Contoso.Clients.Payments \
  --output src/Clients/Payments \
  --clean-output
```

### NSwag

Manifest:

```yaml
client:
  language: csharp
  generator: nswag
  output: src/Clients/Inventory/InventoryClient.cs
  namespace: Contoso.Clients.Inventory
```

Command shape:

```bash
nswag openapi2csclient \
  /input:openapi/inventory.openapi.json \
  /output:src/Clients/Inventory/InventoryClient.cs \
  /namespace:Contoso.Clients.Inventory
```

### Refitter

Manifest:

```yaml
client:
  language: csharp
  generator: refitter
  output: src/Clients/Inventory
  namespace: Contoso.Clients.Inventory
```

Command shape:

```bash
refitter \
  openapi/inventory.openapi.json \
  --output src/Clients/Inventory/Client.cs \
  --namespace Contoso.Clients.Inventory
```

### OpenAPI Generator

Manifest:

```yaml
client:
  language: csharp
  generator: openapi-generator
  output: src/Clients/Billing
  packageName: Contoso.Clients.Billing
```

Command shape:

```bash
openapi-generator-cli generate \
  -i openapi/billing.openapi.json \
  -g csharp \
  -o src/Clients/Billing \
  --package-name Contoso.Clients.Billing
```

### svcutil (SOAP)

Manifest:

```yaml
client:
  language: csharp
  generator: svcutil
  output: src/Clients/Billing/BillingClient.cs
  namespace: Contoso.Clients.Billing
```

Command shape (svcutil does not load imports itself, so every stored file is listed):

```bash
dotnet-svcutil openapi/billing.wsdl openapi/billing.wsdl.ref.types.xsd \
  --outputDir src/Clients/Billing \
  --outputFile BillingClient.cs \
  --noLogo \
  --namespace "*,Contoso.Clients.Billing"
```

---

# 13. Multi-Language Design

SpecWatch starts with .NET/C#, but must avoid hard-coding the entire system around C#.

## 13.1 Language Field

Every client definition must include:

```yaml
language: csharp
```

Future values:

```yaml
language: typescript
language: java
```

## 13.2 Generator Compatibility Matrix

SpecWatch should eventually enforce compatibility:

| Language | Kiota | NSwag | Refitter | OpenAPI Generator | svcutil |
|---|---:|---:|---:|---:|---:|
| C# | Yes | Yes | Yes | Yes | Yes |
| TypeScript | Yes | Yes | No | Yes | No |
| Java | Yes | No | No | Yes | No |

## 13.3 Future TypeScript Example

```yaml
client:
  language: typescript
  generator: openapi-generator
  output: src/generated/payments-client
  packageName: "@contoso/payments-client"
```

## 13.4 Future Java Example

```yaml
client:
  language: java
  generator: openapi-generator
  output: src/generated/payments-client-java
  packageName: com.contoso.payments
```

---

# 14. Azure DevOps Pipeline Design

Moved to the agent repository. The section number is kept so references stay valid.

---

# 15. Pull Request Strategy

Moved to the agent repository. The section number is kept so references stay valid.

---

# 16. Report Format

SpecWatch should generate a machine-readable report.

Default path:

```text
specwatch-report.json
```

Example:

```json
{
  "startedAt": "2026-06-06T10:00:00Z",
  "finishedAt": "2026-06-06T10:01:32Z",
  "manifestPath": "specwatch.yml",
  "apis": [
    {
      "name": "payments",
      "changed": true,
      "source": "https://payments.example.com/openapi.json",
      "snapshotPath": "openapi/payments.openapi.json",
      "generator": "kiota",
      "language": "csharp",
      "output": "src/Clients/Payments",
      "generationSucceeded": true,
      "validationSucceeded": true
    },
    {
      "name": "inventory",
      "changed": false,
      "source": "external-specs/inventory.openapi.json",
      "snapshotPath": "openapi/inventory.openapi.json",
      "generator": "nswag",
      "language": "csharp",
      "output": "src/Clients/Inventory/InventoryClient.cs",
      "generationSucceeded": null,
      "validationSucceeded": null
    }
  ],
  "summary": {
    "totalApis": 2,
    "changedApis": 1,
    "generatedClients": 1,
    "failedApis": 0
  }
}
```

---

# 17. Testing Strategy

## 17.1 Unit Tests

Unit tests should cover:

1. Manifest parsing.
2. Manifest validation.
3. Source factory behavior.
4. Local file spec source.
5. HTTP spec source with anonymous auth.
6. HTTP spec source with bearer auth.
7. Hash change detection.
8. Generator command construction.
9. Command runner behavior.
10. Update report creation.

## 17.2 Integration Tests

Integration tests should cover:

1. Running `specwatch validate`.
2. Running `specwatch check`.
3. Running `specwatch update` with a local test spec.
4. Ensuring snapshot files are updated.
5. Ensuring generation commands are invoked through a fake command runner.
6. Ensuring report JSON is written.

## 17.3 Test Fixtures

Recommended fixtures:

```text
tests/
  fixtures/
    specs/
      payments-v1.openapi.json
      payments-v2.openapi.json
      inventory.openapi.yaml

    manifests/
      minimal-valid.yml
      full-valid.yml
      invalid-missing-source.yml
      invalid-generator.yml
```

---

# 18. Coding Standards

## 18.1 .NET Standards

Use:

- modern C#
- nullable reference types
- dependency injection-friendly services
- async APIs for I/O
- clear result objects
- minimal hidden global state

Recommended target framework initially:

```xml
<TargetFramework>net9.0</TargetFramework>
```

If compatibility is more important, use:

```xml
<TargetFramework>net8.0</TargetFramework>
```

## 18.2 Error Handling

Errors should be actionable.

Bad:

```text
Failed.
```

Good:

```text
Manifest validation failed: API 'payments' is missing client.generator.
```

## 18.3 Logging

Initial logging can use console output.

Future logging may use:

```text
Microsoft.Extensions.Logging
```

## 18.4 Configuration

Manifest parsing should be strict enough to catch typos, but extensible enough to allow future fields.

---

# 19. Security Requirements

SpecWatch must:

1. Never log secret values.
2. Never write secret values to report files.
3. Never commit secret values.
4. Treat remote OpenAPI specs as untrusted input.
5. Allow users to pin generator versions externally.
6. Avoid executing commands from downloaded specs.
7. Only execute commands explicitly configured in the manifest.
8. Mask environment-variable-backed auth values in logs.
9. Prefer allowlisted auth types over arbitrary script hooks in early versions.

---

# 20. Roadmap and Sprint Plan

## Sprint 0 — Repository Bootstrap

Status: Completed

Goals:

- Create solution (`SpecWatch.sln`).
- Create the initial projects described in [Section 6](#6-recommended-repository-structure):
  - `src/SpecWatch.Cli`
  - `src/SpecWatch.Core`
  - `src/SpecWatch.AzureDevOps`
  - `tests/SpecWatch.Core.Tests`
  - `tests/SpecWatch.Cli.Tests`
- Add `README.md`, `LICENSE`, and `.gitignore`.
- Establish the target framework and confirm `dotnet build` / `dotnet test` succeed.

## Sprint 1 — Manifest Parsing and Validation

Status: Completed

Goals:

- Implement manifest configuration models (`SpecWatch.Core/Configuration`).
- Parse `specwatch.yml`.
- Implement `specwatch validate` with actionable errors and exit code `3` on failure.
- Add unit tests and manifest fixtures.

## Sprint 2 — OpenAPI Sources and Change Detection

Status: Completed

Goals:

- Implement `IOpenApiSource`, local file and HTTP sources, and the source factory.
- Implement source authentication (anonymous, bearer, header, basic).
- Implement raw-hash change detection ([Section 11.1](#111-sprint-1-mode-raw-hash)).
- Implement `specwatch check` with exit codes `0`/`2`/`1`/`4`.
- Add unit and integration tests.

## Sprint 3 — Generation Orchestration and Reporting

Status: Completed

Goals:

- Implement `ICommandRunner` / `ProcessCommandRunner`.
- Implement `IClientGenerator` and the initial generators (Kiota, NSwag, Refitter, OpenAPI Generator).
- Implement snapshot updates, the update pipeline (`specwatch update`), validation command execution, and JSON report writing.
- Add unit and integration tests with a fake command runner.

## Sprint 4 — Azure DevOps Integration

Status: Completed

Goals:

- Implement the `SpecWatch.AzureDevOps` provider services.
- Implement `specwatch init azure-devops` scaffolding.
- Provide sample manifests and pipelines under `samples/`.

## Future Sprints

- Normalized-hash and semantic change detection ([Sections 11.2–11.3](#112-future-mode-normalized-hash)).
- Multi-language generation (TypeScript, Java) and compatibility enforcement.
- Per-API pull request strategy ([Section 15.2](#152-future-strategy)).
- Additional CI targets (GitHub Actions, GitLab CI, Bitbucket Pipelines).
- Runtime auth DI helper generation.

---

# 21. Session History

Each implementation session must append a new entry here, per [Section 5.2](#52-sprint-based-development) and [Section 5.3](#53-harness-update-requirement).

## Session 1 — 2026-06-06 — Harness Bootstrap

- **Sprint:** Pre-Sprint 0 (harness setup).
- **Implemented:** Added this `AGENTS.md` agent harness / implementation specification at the
  repository root, establishing it as the source of truth for project direction, architecture,
  and sprint planning. Expanded the roadmap with explicit Sprint 0–4 task lists and a Future
  Sprints section, and added this Session History section.
- **Files changed:** `AGENTS.md` (new).
- **Tests added:** None (documentation-only change).
- **Remaining / incomplete:** No source code, solution, or projects exist yet. Sprint 0
  (Repository Bootstrap) has not been started.
- **Suggested next sprint:** Sprint 0 — Repository Bootstrap.

## Session 2 — 2026-06-06 — Sprint 0: Repository Bootstrap

- **Sprint:** Sprint 0 — Repository Bootstrap (Completed).
- **Implemented:** Created the `SpecWatch.sln` solution and the five projects from
  the recommended repository structure (Section 6): `src/SpecWatch.Core`,
  `src/SpecWatch.Cli` (executable assembly name `specwatch`),
  `src/SpecWatch.AzureDevOps`, `tests/SpecWatch.Core.Tests`, and
  `tests/SpecWatch.Cli.Tests`. All projects target `net9.0` with nullable
  reference types and implicit usings enabled. Wired up project references
  (Cli → Core, AzureDevOps → Core, test projects → their targets) and exposed
  CLI internals to its test project via `InternalsVisibleTo`. Added a minimal CLI
  entry point that prints the version (`--version`) and a command summary.
  Added `README.md`, `LICENSE` (MIT), and a .NET `.gitignore`.
- **Files changed:** `SpecWatch.sln` (new), `.gitignore` (new), `LICENSE` (new),
  `README.md` (updated), `src/SpecWatch.Core/SpecWatch.Core.csproj` (new),
  `src/SpecWatch.Core/AssemblyMarker.cs` (new),
  `src/SpecWatch.Cli/SpecWatch.Cli.csproj` (new),
  `src/SpecWatch.Cli/Program.cs` (new),
  `src/SpecWatch.AzureDevOps/SpecWatch.AzureDevOps.csproj` (new),
  `src/SpecWatch.AzureDevOps/AssemblyMarker.cs` (new),
  `tests/SpecWatch.Core.Tests/SpecWatch.Core.Tests.csproj` (new),
  `tests/SpecWatch.Core.Tests/BootstrapTests.cs` (new),
  `tests/SpecWatch.Cli.Tests/SpecWatch.Cli.Tests.csproj` (new),
  `tests/SpecWatch.Cli.Tests/BootstrapTests.cs` (new).
- **Tests added:** Bootstrap tests in both test projects confirming the solution
  builds and the test harness runs (`dotnet test` passes: 2 tests, 0 failures).
- **Build/test commands:** `dotnet build SpecWatch.sln` and
  `dotnet test SpecWatch.sln` both succeed on the .NET 9 / .NET 10 SDK.
- **Remaining / incomplete:** No manifest parsing, sources, change detection,
  generation, reporting, or Azure DevOps logic yet — these begin in Sprint 1.
  The CLI currently only handles `--version` and a help summary.
- **Suggested next sprint:** Sprint 1 — Manifest Parsing and Validation.

## Session 3 — 2026-06-06 — Sprints 1–4: Core, Pipeline, and Azure DevOps

- **Sprints:** Sprint 1, Sprint 2, Sprint 3, Sprint 4 (all Completed).
- **Implemented:**
  - **Sprint 1 — Manifest Parsing and Validation:** Added YamlDotNet-backed
    configuration models (`SpecWatch.Core/Configuration`), `ManifestLoader`,
    `ManifestValidator`/`ManifestValidationResult`, `ExitCodes`, and the
    `specwatch validate` command. Validation covers required fields, supported
    generators/languages, and snapshot/output path collisions (exit code `3`).
  - **Sprint 2 — OpenAPI Sources and Change Detection:** Added `IOpenApiSource`
    with local-file and HTTP sources, `OpenApiSourceFactory`, secret resolution
    by environment-variable name (`ISecretResolver`), raw-hash change detection
    (`HashSpecChangeDetector`), the `SpecWatchRunner.CheckAsync` pipeline, and the
    `specwatch check` command (exit codes `0`/`2`/`1`/`4`).
  - **Sprint 3 — Generation Orchestration and Reporting:** Added
    `ICommandRunner`/`ProcessCommandRunner` (+ `CommandLineParser`), the
    `IClientGenerator` abstraction with Kiota, NSwag, Refitter, and OpenAPI
    Generator implementations plus `ClientGeneratorFactory`, snapshot updates, the
    `SpecWatchRunner.UpdateAsync` pipeline (fetch → detect → write snapshot →
    generate → run validation → write report), JSON report writing
    (`ReportWriter`/`UpdateReport`), and the `specwatch update` command.
  - **Sprint 4 — Azure DevOps Integration:** Implemented `AzureDevOpsOptions`,
    `AzureDevOpsGitService` (prepare branch, commit, push), and
    `AzureDevOpsPullRequestService` (single PR for all changes via `az repos pr`,
    skipping when an active PR exists). Implemented `specwatch init azure-devops`
    scaffolding (writes `specwatch.yml` + `azure-pipelines.yml`, refuses to
    overwrite without `--force`). Added `samples/dotnet-kiota` and
    `samples/dotnet-nswag` with example manifests and pipelines.
- **Files changed:** New code under `src/SpecWatch.Core/{Configuration,Sources,
  ChangeDetection,Generation,Execution,Reporting,Pipeline}`, `src/SpecWatch.Core/
  ExitCodes.cs`, CLI commands under `src/SpecWatch.Cli/Commands`
  (`Validate`/`Check`/`Update`/`Init` + `InitTemplates`) and `CliApplication`,
  Azure DevOps services under `src/SpecWatch.AzureDevOps` (replacing the
  placeholder `AssemblyMarker`), `samples/**`, and tests under
  `tests/SpecWatch.Core.Tests/**` and `tests/SpecWatch.Cli.Tests/**`.
- **Tests added:** 73 tests total (63 in Core.Tests, 10 in Cli.Tests) covering
  manifest load/validation, sources/auth, change detection, generators, the
  update pipeline (with a fake command runner), report writing, the Azure DevOps
  git and PR services, and the `validate`/`init` CLI commands. `dotnet test
  SpecWatch.sln` passes with 0 failures.
- **Build/test commands:** `dotnet build SpecWatch.sln`, `dotnet test SpecWatch.sln`.
- **Security:** Secrets are resolved only by environment-variable name and never
  logged or stored; process execution uses argument lists (no shell) to avoid
  injection (Sections 5.7 and 19).
- **Remaining / incomplete:** Change detection is raw-hash only (normalized-hash
  and semantic diff are future work); generation is C#-only; PR strategy is a
  single PR for all changes; only Azure DevOps CI is scaffolded. The optional
  `docs/` set (manifest/generators/auth/azure-devops/roadmap) was not added.
- **Suggested next sprint:** A "Future Sprints" item — normalized-hash/semantic
  change detection, or multi-language generation with the compatibility matrix.

## Session 4 — 2026-06-16 — Cross-Platform Binary Release Workflow

- **Sprint:** Tooling/CI add-on (outside the original Sprint 0–4 scope).
- **Implemented:** Added a GitHub Actions workflow
  (`.github/workflows/release.yml`) that builds the `specwatch` CLI as a
  self-contained, single-file binary for Linux (x64, arm64), macOS (x64, arm64),
  and Windows (x64, arm64) using `dotnet publish`. The workflow runs on pushes
  to `main`, pull requests, version tags (`v*`), and manual dispatch. Each build
  uploads a per-platform archive (`*.tar.gz` for Unix, `*.zip` for Windows) as a
  workflow artifact. When triggered by a `v*` tag, a `release` job downloads all
  artifacts, generates a `SHA256SUMS.txt`, and publishes a GitHub Release with
  the archives attached. README updated with a "Download prebuilt binaries"
  section.
- **Files changed:** `.github/workflows/release.yml` (new), `README.md`
  (updated), `AGENTS.md` (this entry).
- **Tests added:** None — workflow-only change exercised by GitHub Actions.
- **Build/test commands:** Unchanged (`dotnet build SpecWatch.sln`,
  `dotnet test SpecWatch.sln`).
- **Remaining / incomplete:** No code-signing/notarization for macOS or Windows
  binaries; release notes are auto-generated rather than curated; no Homebrew/
  winget/apt packaging.
- **Suggested next sprint:** Resume the original "Future Sprints" backlog —
  normalized-hash/semantic change detection or multi-language generation.

## Session 5 — 2026-06-16 — Manual Release Trigger

- **Sprint:** Tooling/CI add-on (outside the original Sprint 0–4 scope).
- **Implemented:** Extended `.github/workflows/release.yml` so the release job
  can also be triggered manually via `workflow_dispatch`. Added two inputs to
  the workflow: `release_tag` (the tag for the GitHub Release; leave empty to
  skip release creation) and `prerelease` (mark as prerelease). The release
  job's `if` now permits `workflow_dispatch` runs that supply a non-empty
  `release_tag`, in addition to existing `v*` tag pushes. A new "Resolve
  release tag" step picks the tag from `GITHUB_REF` for tag pushes or from
  `inputs.release_tag` for manual runs, and the "Create GitHub Release" step
  passes `tag_name`, `name`, and `prerelease` accordingly. This lets
  maintainers cut a release from already-built artifacts on demand without
  pushing a tag.
- **Files changed:** `.github/workflows/release.yml`, `AGENTS.md` (this entry).
- **Tests added:** None — workflow-only change exercised by GitHub Actions.
- **Build/test commands:** Unchanged (`dotnet build SpecWatch.sln`,
  `dotnet test SpecWatch.sln`).
- **Remaining / incomplete:** Same caveats as Session 4 (no code signing, no
  curated release notes, no package-manager distribution).
- **Suggested next sprint:** Resume the original "Future Sprints" backlog.

## Session 6 — 2026-07-13 — GitHub Actions sample and demo workflow

- **Sprint:** Future Sprints — Additional CI targets (GitHub Actions).
- **Implemented:** Added a `samples/dotnet-kiota-github/` sample demonstrating
  SpecWatch running on GitHub Actions. Includes a `specwatch.yml` manifest
  (Kiota/C# with bearer auth, mirrors the existing `dotnet-kiota` sample) and
  a `samples/dotnet-kiota-github/.github/workflows/specwatch.yml` template
  (daily schedule + `workflow_dispatch`, `gh pr create/list`, `$GITHUB_OUTPUT`).
  Added a live demo workflow at `.github/workflows/specwatch.yml` that builds
  specwatch from source and runs `specwatch validate` + `specwatch check` against
  local test fixtures (no external URLs or generators required). Added
  `.github/specwatch-demo.yml` as the demo manifest. Also cleaned up leftover
  test-run artifacts that had been committed under `src/SpecWatch.Cli/`.
- **Files changed:**
  `samples/dotnet-kiota-github/specwatch.yml` (new),
  `samples/dotnet-kiota-github/.github/workflows/specwatch.yml` (new),
  `.github/workflows/specwatch.yml` (new),
  `.github/specwatch-demo.yml` (new),
  `AGENTS.md` (this entry).
- **Tests added:** None (workflow/sample change only).
- **Remaining / incomplete:** No `specwatch init github-actions` CLI scaffolding
  yet; that would be a natural follow-up to match `specwatch init azure-devops`.
- **Suggested next sprint:** Implement `specwatch init github-actions` scaffolding,
  or normalized-hash/semantic change detection.

## Session 7 — 2026-07-14 — Fix Demo run workflow path resolution

- **Sprint:** Future Sprints — Additional CI targets (GitHub Actions).
- **Implemented:** Investigated failed GitHub Actions run `29296042007` (job
  `86969659072`) and fixed the demo manifest path resolution issue. The
  `.github/specwatch-demo.yml` manifest was loaded from `.github/`, but its
  local file source path was written as if it were rooted at the repository
  root. Updated `source.path` to use a manifest-relative path
  (`../tests/fixtures/specs/payments-v1.openapi.json`) so `specwatch check`
  can resolve the fixture correctly in CI. Added a focused CLI test to assert
  the demo manifest resolves successfully and returns `ChangesDetected` instead
  of source-fetch failure.
- **Files changed:** `.github/specwatch-demo.yml`,
  `tests/SpecWatch.Cli.Tests/DemoManifestTests.cs`, `AGENTS.md` (this entry).
- **Tests added:** `DemoManifestTests.Check_DemoManifest_UsesManifestRelativeSourcePath`.
- **Build/test commands:** `dotnet build SpecWatch.sln`,
  `dotnet test tests/SpecWatch.Cli.Tests/SpecWatch.Cli.Tests.csproj`,
  `dotnet test SpecWatch.sln`.
- **Remaining / incomplete:** `specwatch init github-actions` scaffolding is
  still not implemented.
- **Suggested next sprint:** Implement `specwatch init github-actions`
  scaffolding, or normalized-hash/semantic change detection.

## Session 8 — 2026-12-30 — End-to-end fixes

- **Sprint:** Bug fixes to Sprints 1–4 (no new sprint started).
- **Implemented:**
  - A failed generation or validation now restores the previous snapshot. It used
    to keep the new one, so the next run reported "unchanged" and the client
    stayed stale. With `failOnValidationError: false` the new snapshot is kept.
  - Refitter: the spec is passed as a positional argument (`--openapi` does not
    exist), and a directory output gets a file name (`<className|Client>.cs`)
    unless `--multiple-files` is passed.
  - Generator errors written to standard output are now reported.
  - An empty `apis:` key reports a validation error instead of crashing.
  - `Directory.Build.props` sets `RollForward=Major`, so the CLI and tests run on
    machines with only a newer runtime (e.g. .NET 10).
  - Pipeline templates and samples install the generator and the SpecWatch release
    binary (`dotnet tool restore` put neither on `PATH`), and write the report
    outside the working tree so `git add .` does not commit it. The GitHub sample
    creates missing PR labels.
  - YamlDotNet 18.0.0 → 18.1.2 (GHSA-r5w3-c3gf-w53h).
- **Files changed:** `Directory.Build.props` (new), `src/SpecWatch.Core/**`,
  `src/SpecWatch.Cli/Commands/InitTemplates.cs`, `samples/**`, `tests/**`,
  `AGENTS.md`.
- **Tests added:** snapshot restore and retry, Refitter arguments and output,
  empty `apis`. `DemoManifestTests` no longer needs network access. All four
  generators were also run by hand against the Petstore spec and the clients built.
- **Build/test commands:** Unchanged.
- **Remaining / incomplete:** No GitHub Release exists yet, so the install step in
  the templates fails until one is published. No workflow runs `dotnet test`.
  Generation is C#-only. On Windows, `openapi-generator-cli` installed through npm
  is a `.cmd` shim and is untested.
- **Suggested next sprint:** Publish a first release, then package SpecWatch as a
  Claude Code plugin, or multi-language generation.

## Session 9 — 2026-12-30 — Claude plugin and product split

- **Sprint:** Packaging, requested by the maintainer (outside Sprints 0–4).
- **Implemented:**
  - Defined the plugin/agent boundary (Section 3.1).
  - Added the free Claude Code plugin (one skill, `generate-client`) and a
    marketplace file, so the repository is its own marketplace.
  - The CLI is packable as the `SpecWatch` .NET tool.
  - The release workflow now runs the tests first, versions binaries and package
    from the tag, and publishes to NuGet when `NUGET_API_KEY` is set.
- **Files changed:** `.claude-plugin/marketplace.json` (new),
  `plugins/specwatch/**` (new), `src/SpecWatch.Cli/SpecWatch.Cli.csproj`,
  `src/SpecWatch.Cli/README.md` (new), `.github/workflows/release.yml`,
  `README.md`, `AGENTS.md`.
- **Tests added:** None automated. The plugin was validated, installed and run
  against a real spec.
- **Build/test commands:** `dotnet pack src/SpecWatch.Cli -c Release`,
  `claude plugin validate .`, `claude plugin validate plugins/specwatch --profile directory`.
- **Remaining / incomplete:** No release or NuGet package is published yet, so the
  plugin's install step for the CLI fails until then. The plugin has no icon, which
  the Anthropic directory asks for. Bump `version` in `plugin.json` for every
  plugin change, or users will not get it.
- **Suggested next sprint:** Package the GitHub agent as a reusable action, or add
  TypeScript generation.

## Session 10 — 2026-12-30 — Separate the command line tool from the agent

- **Sprint:** Restructuring, requested by the maintainer (outside Sprints 0–4).
- **Implemented:** Moved everything agent-related into `agent/`, with its own
  solution, test project and CI workflow. `SpecWatch.AzureDevOps` no longer
  references `SpecWatch.Core`; it has its own small `ICommandRunner`. Removed
  `specwatch init` from the command line tool, since it only scaffolded agent
  pipelines; the samples under `agent/samples` replace it. Section 3.1 has the rules.
- **Files changed:** `agent/**` (moved from `src/SpecWatch.AzureDevOps`,
  `samples/` and `tests/SpecWatch.Core.Tests/AzureDevOps`), `SpecWatch.sln`,
  `src/SpecWatch.Cli/**`, `tests/**`, `.github/workflows/agent.yml` (new),
  `.github/workflows/specwatch.yml`, `README.md`, `AGENTS.md`.
- **Tests added:** None. The Azure DevOps tests moved; the `init` tests were
  removed with the command.
- **Build/test commands:** `dotnet test SpecWatch.sln`.
- **Remaining / incomplete:** The sample pipelines call `git` and `az` directly and
  do not use `SpecWatch.AzureDevOps`. Nothing reads the manifest's
  `settings.pullRequest` block yet.
- **Suggested next sprint:** Publish a first release, then package the GitHub agent
  as a reusable action.

## Session 11 — 2026-12-30 — New repository

- **Sprint:** Restructuring, requested by the maintainer.
- **Implemented:** Moved the command line tool and the Claude plugin to this
  repository with a new history, and the agent to its own repository. Earlier
  entries describe the original combined repository, so some paths no longer exist.
- **Files changed:** `README.md`, `AGENTS.md`, `plugins/specwatch/README.md`,
  `.github/workflows/specwatch.yml`, links to the repository, and
  the license files.
- **License:** The command line tool and plugin are MIT; the agent is commercial.
  `THIRD-PARTY-NOTICES.txt` ships with every binary and package; update it when
  dependencies change.
- **Tests added:** None.
- **Suggested next sprint:** Publish the first release.

## Session 12 — 2026-12-30 — NuGet Trusted Publishing

- **Sprint:** Release tooling, requested by the maintainer.
- **Implemented:** The release workflow publishes to NuGet through Trusted
  Publishing instead of a stored API key. A separate `nuget` job holds the only
  `id-token: write` permission and runs when the `NUGET_USER` repository variable is
  set. The policy on nuget.org must name the workflow file `release.yml`.
- **Files changed:** `.github/workflows/release.yml`, `README.md`, `AGENTS.md`.
- **Tests added:** None. The publish step first runs with the first release.
- **Suggested next sprint:** Publish the first release.

## Session 13 — 2026-12-30 — Split specs and SOAP

- **Sprint:** New feature, requested by the maintainer (planned for 0.2.0).
- **Implemented:** Specs split across files are fetched, compared and rolled back as a
  whole (Section 7.3), and the `svcutil` generator creates SOAP clients from WSDL.
- **Files changed:** `src/SpecWatch.Core/Bundling/**` (new),
  `src/SpecWatch.Core/Generation/SvcutilClientGenerator.cs` (new), sources, change
  detection, runner, reporting, `check`/`update` output, tests, `README.md`,
  `src/SpecWatch.Cli/README.md`, `AGENTS.md`.
- **Architecture:** `IOpenApiSource.FetchReferenceAsync` decides which references may be
  loaded. `ISpecChangeDetector.Detect` takes a `SpecBundle`.
- **Tests added:** Merging, name clashes, cycles, blocked locations, DTDs, credentials,
  change detection and rollback of referenced files, svcutil arguments. All five
  generators were also run by hand against split specs and the clients compiled.
- **Remaining / incomplete:** Existing users of split OpenAPI specs get one "changed"
  result after upgrading, because the snapshot is now the merged document. The Claude
  plugin does not know about SOAP yet. JSON Schema `$id`-based references are not resolved.
- **Suggested next sprint:** Release 0.2.0, then teach the plugin about SOAP.

## Session 14 — 2026-12-30 — README quick start

- **Sprint:** Documentation, requested by the maintainer.
- **Implemented:** Added an OpenAPI quick start to `README.md`. SpecWatch 0.2.0 is released.
- **Files changed:** `README.md`, `AGENTS.md`.
- **Tests added:** None. The steps were followed by hand in a new project.
- **Suggested next sprint:** Teach the plugin about SOAP.

## Session 15 — 2026-12-30 — SOAP in the Claude plugin

- **Sprint:** Plugin feature, requested by the maintainer.
- **Implemented:** The `generate-client` skill handles WSDL with the `svcutil` generator.
  Plugin version 0.2.0.
- **Files changed:** `plugins/specwatch/**`, `.claude-plugin/marketplace.json`, `AGENTS.md`.
- **Tests added:** None automated. The plugin was validated and run on a sample WSDL.
- **Suggested next sprint:** Try real-world WSDLs, or add TypeScript generation.
