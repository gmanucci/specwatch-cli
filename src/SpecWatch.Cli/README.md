# SpecWatch

Keeps generated API clients in sync with OpenAPI contracts.

```bash
dotnet tool install --global SpecWatch
specwatch validate --manifest specwatch.yml
specwatch check --manifest specwatch.yml
specwatch update --manifest specwatch.yml
```

SpecWatch runs a generator that you install separately: Kiota, NSwag, Refitter or
OpenAPI Generator, or `dotnet-svcutil` for SOAP services.

Open source under the MIT License. For scheduled updates through pull requests, or
hosted use, see the commercial [SpecWatch Agent](https://github.com/gmanucci/specwatch-agent). See also the [documentation](https://github.com/gmanucci/specwatch-cli).
