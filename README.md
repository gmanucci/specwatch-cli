# SpecWatch

**SpecWatch keeps generated API clients in sync with OpenAPI contracts.**

SpecWatch reads your OpenAPI specs, regenerates the client code when they change,
and validates the result. It generates C# clients with Kiota, NSwag, Refitter or
OpenAPI Generator.

Use the `specwatch` command line tool directly, or through the free Claude Code
plugin, which generates a client on demand from a spec URL or file:

```
/plugin install specwatch --marketplace gmanucci/specwatch-cli
```

See the [plugin README](plugins/specwatch/README.md).

> The full project specification, architecture, sprint plan, and agent operating
> rules live in [`AGENTS.md`](AGENTS.md), which is the source of truth for this
> repository.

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
