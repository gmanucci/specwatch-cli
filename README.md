# SpecWatch

**SpecWatch keeps generated API clients in sync with OpenAPI contracts.**

SpecWatch reads your OpenAPI specs, regenerates the client code when they change,
and validates the result. It generates C# clients with Kiota, NSwag, Refitter or
OpenAPI Generator, and SOAP clients from WSDL with svcutil.

Use the `specwatch` command line tool directly, or through the free Claude Code
plugin, which generates a client on demand from a spec URL or file:

```
/plugin install specwatch --marketplace gmanucci/specwatch-cli
```

See the [plugin README](plugins/specwatch/README.md).

> The full project specification, architecture, sprint plan, and agent operating
> rules live in [`AGENTS.md`](AGENTS.md), which is the source of truth for this
> repository.

## Quick start

1. Install SpecWatch and a generator, here Kiota (needs the .NET SDK 9.0 or later):

   ```bash
   dotnet tool install --global SpecWatch
   dotnet tool install --global Microsoft.OpenApi.Kiota
   ```

2. In your project folder, add the package that Kiota clients need:

   ```bash
   dotnet add package Microsoft.Kiota.Bundle
   ```

3. Create `specwatch.yml` in the same folder:

   ```yaml
   version: 1
   apis:
     - name: petstore
       source:
         type: url
         url: https://raw.githubusercontent.com/swagger-api/swagger-petstore/master/src/main/resources/openapi.yaml
       snapshot:
         path: openapi/petstore.yaml
       client:
         language: csharp
         generator: kiota
         output: Clients/Petstore
         namespace: MyApp.Clients.Petstore
         className: PetstoreClient
       validation:
         commands:
           - dotnet build
   ```

   For a local spec, use `type: file` and `path:` instead of `type: url` and `url:`.

4. Generate the client:

   ```bash
   specwatch update
   ```

Commit `specwatch.yml`, the snapshot and the client. Run `specwatch update` again
whenever you want to check for changes: if the spec changed, SpecWatch regenerates the
client and runs the `validation` commands. `specwatch check` only reports changes.

## Repository layout

```text
src/
  SpecWatch.Cli/          # `specwatch` command-line executable
  SpecWatch.Core/         # Core engine (sources, change detection, generation)
plugins/
  specwatch/              # Claude Code plugin
tests/
  SpecWatch.Core.Tests/   # Unit tests for the core engine
  SpecWatch.Cli.Tests/    # Tests for the CLI
```

## Requirements

- [.NET SDK](https://dotnet.microsoft.com/) 9.0 or later

## Build and test

```bash
dotnet build SpecWatch.sln
dotnet test SpecWatch.sln
```

## Run

```bash
dotnet run --project src/SpecWatch.Cli -- --version
```

## Install the command line tool

```bash
dotnet tool install --global SpecWatch
```

## SOAP services

SpecWatch generates SOAP clients from WSDL with Microsoft's `dotnet-svcutil`:

```bash
dotnet tool install --global dotnet-svcutil --allow-roll-forward
```

```yaml
version: 1
apis:
  - name: billing
    source:
      type: url
      url: https://billing.example.com/service.svc?wsdl
    snapshot:
      path: openapi/billing.wsdl
    client:
      language: csharp
      generator: svcutil
      output: src/Clients/Billing/BillingClient.cs
      namespace: Acme.Billing
```

The project that contains the client needs the `System.ServiceModel.Http` package.

## Specs split across files

SpecWatch follows references to other files and detects changes in any of them:

- **OpenAPI:** the files are merged into one JSON document, stored as the snapshot.
- **WSDL:** imported WSDL and XSD files are stored next to the snapshot as
  `<snapshot>.ref.<name>`. Commit them together with the snapshot.

Specs are untrusted, so references are only followed on the same site (scheme, host
and port) for URLs, and inside the manifest's or the spec's folder for local files.
SpecWatch prints a warning for any other reference and does not track it.

## Download prebuilt binaries

Prebuilt, self-contained `specwatch` binaries are produced by the
[Build and Release Binaries](.github/workflows/release.yml) GitHub Actions
workflow for Linux, macOS, and Windows (x64 and arm64).

- **Latest release:** download platform archives from the repository's
  [Releases](../../releases/latest) page. Each release also includes a
  `SHA256SUMS.txt` file for verification.
- **Per-commit builds:** every workflow run uploads the binaries as artifacts,
  downloadable from the run's summary page.

Archive contents:

| Platform              | Archive                               | Binary          |
|-----------------------|---------------------------------------|-----------------|
| Linux x64 / arm64     | `specwatch-linux-{x64,arm64}.tar.gz`  | `specwatch`     |
| macOS x64 / arm64     | `specwatch-osx-{x64,arm64}.tar.gz`    | `specwatch`     |
| Windows x64 / arm64   | `specwatch-win-{x64,arm64}.zip`       | `specwatch.exe` |

The binaries are self-contained and do not require a .NET SDK or runtime to be
installed. To cut a release, push a tag matching `v*` (for example, `v0.1.0`).
The same workflow publishes the .NET tool to NuGet through
[Trusted Publishing](https://learn.microsoft.com/nuget/nuget-org/trusted-publishing)
when the `NUGET_USER` repository variable holds the nuget.org username.

## License

The command line tool and the Claude plugin are open source under the
[MIT License](LICENSE).

For scheduled updates through pull requests, or hosted use, see the
[SpecWatch Agent](https://github.com/gmanucci/specwatch-agent), a separate commercial product.
