using SpecWatch.Core.Configuration;
using SpecWatch.Core.Generation;
using SpecWatch.Core.Tests.Execution;

namespace SpecWatch.Core.Tests.Generation;

public class ClientGeneratorTests
{
    private static ApiWatchDefinition Api(GenerationDefinition client) => new()
    {
        Name = "payments",
        Snapshot = new SnapshotDefinition { Path = "openapi/payments.json" },
        Client = client,
    };

    [Fact]
    public async Task Kiota_BuildsExpectedCommand()
    {
        var runner = new FakeCommandRunner();
        var generator = new KiotaClientGenerator(runner, "/repo");
        var api = Api(new GenerationDefinition
        {
            Language = "csharp",
            Generator = "kiota",
            Output = "src/Clients/Payments",
            Namespace = "Contoso.Clients.Payments",
            ClassName = "PaymentsClient",
            CleanOutput = true,
        });

        var result = await generator.GenerateAsync(api);

        Assert.True(result.Success);
        var (fileName, args, workingDir) = Assert.Single(runner.Invocations);
        Assert.Equal("kiota", fileName);
        Assert.Equal("/repo", workingDir);
        Assert.Contains("generate", args);
        Assert.Contains("--language", args);
        Assert.Contains("CSharp", args);
        Assert.Contains("PaymentsClient", args);
        Assert.Contains("Contoso.Clients.Payments", args);
        Assert.Contains("--clean-output", args);
        Assert.Equal(Path.Combine("/repo", "openapi/payments.json"), args[args.ToList().IndexOf("--openapi") + 1]);
    }

    [Fact]
    public async Task NSwag_BuildsSlashStyleArguments()
    {
        var runner = new FakeCommandRunner();
        var generator = new NSwagClientGenerator(runner, "/repo");
        var api = Api(new GenerationDefinition
        {
            Language = "csharp",
            Generator = "nswag",
            Output = "src/Clients/Inventory/InventoryClient.cs",
            Namespace = "Contoso.Clients.Inventory",
        });

        var result = await generator.GenerateAsync(api);

        Assert.True(result.Success);
        var (fileName, args, _) = Assert.Single(runner.Invocations);
        Assert.Equal("nswag", fileName);
        Assert.Contains("openapi2csclient", args);
        Assert.Contains(args, a => a.StartsWith("/output:"));
        Assert.Contains(args, a => a == "/namespace:Contoso.Clients.Inventory");
    }

    [Fact]
    public async Task Refitter_BuildsExpectedCommand()
    {
        var runner = new FakeCommandRunner();
        var generator = new RefitterClientGenerator(runner, "/repo");
        var api = Api(new GenerationDefinition
        {
            Language = "csharp",
            Generator = "refitter",
            Output = "src/Clients/Inventory",
            Namespace = "Contoso.Clients.Inventory",
        });

        await generator.GenerateAsync(api);

        var (fileName, args, _) = Assert.Single(runner.Invocations);
        Assert.Equal("refitter", fileName);
        Assert.Equal(Path.Combine("/repo", "openapi/payments.json"), args[0]);
        Assert.DoesNotContain("--openapi", args);
        Assert.Contains("--namespace", args);
    }

    [Theory]
    [InlineData("out/Api.cs", null, "out/Api.cs")]
    [InlineData("out", "--multiple-files", "out")]
    [InlineData("out", null, "out/Client.cs")]
    public async Task Refitter_ResolvesOutputFile(string output, string? extraArgument, string expected)
    {
        var runner = new FakeCommandRunner();
        var api = Api(new GenerationDefinition
        {
            Language = "csharp",
            Generator = "refitter",
            Output = output,
            AdditionalArguments = extraArgument is null ? [] : [extraArgument],
        });

        await new RefitterClientGenerator(runner, "/repo").GenerateAsync(api);

        var args = Assert.Single(runner.Invocations).Arguments;
        Assert.Equal(expected, args[args.ToList().IndexOf("--output") + 1].Replace('\\', '/'));
    }

    [Fact]
    public async Task OpenApiGenerator_BuildsExpectedCommand()
    {
        var runner = new FakeCommandRunner();
        var generator = new OpenApiGeneratorClientGenerator(runner, "/repo");
        var api = Api(new GenerationDefinition
        {
            Language = "csharp",
            Generator = "openapi-generator",
            Output = "src/Clients/Billing",
            PackageName = "Contoso.Clients.Billing",
        });

        await generator.GenerateAsync(api);

        var (fileName, args, _) = Assert.Single(runner.Invocations);
        Assert.Equal("openapi-generator-cli", fileName);
        Assert.Contains("-g", args);
        Assert.Contains("csharp", args);
        Assert.Contains("--package-name", args);
        Assert.Contains("Contoso.Clients.Billing", args);
    }

    [Fact]
    public async Task Generator_CommandFailure_ReportsFailure()
    {
        var runner = new FakeCommandRunner(exitCode: 1);
        var generator = new KiotaClientGenerator(runner, "/repo");
        var api = Api(new GenerationDefinition
        {
            Language = "csharp",
            Generator = "kiota",
            Output = "out",
        });

        var result = await generator.GenerateAsync(api);

        Assert.False(result.Success);
        Assert.Equal(1, result.ExitCode);
    }

    [Theory]
    [InlineData("kiota", typeof(KiotaClientGenerator))]
    [InlineData("nswag", typeof(NSwagClientGenerator))]
    [InlineData("refitter", typeof(RefitterClientGenerator))]
    [InlineData("openapi-generator", typeof(OpenApiGeneratorClientGenerator))]
    [InlineData("svcutil", typeof(SvcutilClientGenerator))]
    public void Factory_CreatesCorrectGenerator(string name, Type expected)
    {
        var factory = new ClientGeneratorFactory(new FakeCommandRunner());
        Assert.True(factory.IsSupported(name));
        Assert.IsType(expected, factory.Create(name));
    }

    [Fact]
    public void Factory_UnknownGenerator_Throws()
    {
        var factory = new ClientGeneratorFactory(new FakeCommandRunner());
        Assert.False(factory.IsSupported("bogus"));
        Assert.Throws<ArgumentException>(() => factory.Create("bogus"));
    }

    [Theory]
    [InlineData(0, false)]
    [InlineData(1, true)]
    public async Task Svcutil_PassesReferences_AndKeepsClientOnlyOnFailure(int exitCode, bool clientKept)
    {
        var directory = Directory.CreateTempSubdirectory("specwatch-svcutil-").FullName;
        try
        {
            var client = Path.Combine(directory, "Client.cs");
            var reference = Path.Combine(directory, "calc.wsdl.ref.types.xsd");
            File.WriteAllText(client, "old");
            File.WriteAllText(reference, "");
            var runner = new FakeCommandRunner(exitCode);
            var api = Api(new GenerationDefinition { Generator = "svcutil", Output = "Client.cs", Namespace = "Acme" });
            api.Snapshot = new SnapshotDefinition { Path = "calc.wsdl" };

            await new SvcutilClientGenerator(runner, directory).GenerateAsync(api);

            var (fileName, args, _) = Assert.Single(runner.Invocations);
            Assert.Equal("dotnet-svcutil", fileName);
            Assert.Equal(
                [Path.Combine(directory, "calc.wsdl"), reference, "--outputDir", ".", "--outputFile", "Client.cs",
                    "--noLogo", "--namespace", "*,Acme"],
                args);

            // The fake tool writes nothing, so the old file is only there if it was put back.
            Assert.Equal(clientKept, File.Exists(client));
            Assert.False(File.Exists(client + ".bak"));
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
