# SpecWatch plugin for Claude Code

Generate a typed C# API client from an OpenAPI spec or a SOAP WSDL by asking Claude. The plugin
is free and open source.

## Install

```
/plugin install specwatch --marketplace gmanucci/specwatch-cli
```

You also need the .NET SDK (9.0 or later), the SpecWatch command line tool and one
generator. Claude checks for these and asks before installing anything:

```bash
dotnet tool install --global SpecWatch
dotnet tool install --global Microsoft.OpenApi.Kiota
```

SOAP needs SpecWatch 0.2.0 or later, and `dotnet-svcutil` as the generator.

## Use

> Generate a C# client for https://petstore3.swagger.io/api/v3/openapi.json

> Generate a C# client for the SOAP service at https://billing.example.com/service.svc?wsdl

Claude writes a `specwatch.yml`, runs the generator, builds your project and shows
you how to call the client. Ask again when the API changes to refresh it. Kiota,
NSwag, Refitter and OpenAPI Generator are supported, and svcutil for SOAP.

## License

The plugin and the SpecWatch command line tool are open source under the MIT
License. For scheduled updates through pull requests, or hosted use, see the
[SpecWatch Agent](https://github.com/gmanucci/specwatch-agent), a separate commercial product.

## What it runs and sends

The plugin contains one skill and no hooks, servers or binaries. The SpecWatch
command line tool downloads only the spec URLs you configure, and files they
reference on the same site, and collects no usage data. Credentials for protected specs are read from environment variables that you
name, and are sent only to that spec's site. The generators are third-party tools,
and some send their own usage data; see their documentation to turn that off.
