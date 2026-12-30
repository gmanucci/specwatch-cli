using SpecWatch.Core.Bundling;
using SpecWatch.Core.Configuration;
using SpecWatch.Core.Execution;

namespace SpecWatch.Core.Generation;

/// <summary>Generates a .NET client for a SOAP service from WSDL (see AGENTS.md, Section 12.3).</summary>
public sealed class SvcutilClientGenerator : ClientGeneratorBase
{
    public SvcutilClientGenerator(ICommandRunner commandRunner, string? baseDirectory = null)
        : base(commandRunner, baseDirectory)
    {
    }

    public override string Name => "svcutil";

    protected override string FileName => "dotnet-svcutil";

    public override async Task<GeneratorResult> GenerateAsync(
        ApiWatchDefinition api,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(api);

        // svcutil refuses to overwrite a file. Set the current client aside rather than
        // deleting it, so that a failure does not lose it.
        var output = string.IsNullOrWhiteSpace(api.Client?.Output) ? null : ResolvePath(ResolveOutput(api.Client));
        var backup = output + ".bak";
        var hadOutput = File.Exists(output);
        if (hadOutput)
        {
            File.Move(output!, backup, overwrite: true);
        }

        var succeeded = false;
        try
        {
            var result = await base.GenerateAsync(api, cancellationToken).ConfigureAwait(false);
            succeeded = result.Success;
            return result;
        }
        finally
        {
            if (hadOutput && succeeded)
            {
                File.Delete(backup);
            }
            else if (hadOutput)
            {
                File.Move(backup, output!, overwrite: true);
            }
        }
    }

    protected override IReadOnlyList<string> BuildArguments(ApiWatchDefinition api, string inputPath)
    {
        var client = api.Client!;
        var output = ResolveOutput(client);
        var directory = Path.GetDirectoryName(output);

        // svcutil does not load imported files by itself; it needs all of them listed.
        List<string> args =
        [
            inputPath,
            .. SpecSnapshot.ReferencePaths(inputPath),
            "--outputDir", string.IsNullOrEmpty(directory) ? "." : directory,
            "--outputFile", Path.GetFileName(output),
            "--noLogo",
        ];

        if (!string.IsNullOrWhiteSpace(client.Namespace))
        {
            args.Add("--namespace");
            args.Add($"*,{client.Namespace}");
        }

        args.AddRange(client.AdditionalArguments);
        return args;
    }

    private static string ResolveOutput(GenerationDefinition client) =>
        client.Output!.EndsWith(".cs", StringComparison.OrdinalIgnoreCase)
            ? client.Output
            : Path.Combine(client.Output, "Client.cs");
}
