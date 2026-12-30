using SpecWatch.Core.Configuration;
using SpecWatch.Core.Execution;

namespace SpecWatch.Core.Generation;

/// <summary>Generates a .NET client using Refitter (see AGENTS.md, Section 12.3).</summary>
public sealed class RefitterClientGenerator : ClientGeneratorBase
{
    public RefitterClientGenerator(ICommandRunner commandRunner, string? baseDirectory = null)
        : base(commandRunner, baseDirectory)
    {
    }

    public override string Name => "refitter";

    protected override string FileName => "refitter";

    protected override IReadOnlyList<string> BuildArguments(ApiWatchDefinition api, string inputPath)
    {
        var client = api.Client!;
        var args = new List<string>
        {
            // Refitter takes the spec as a positional argument.
            inputPath,
            "--output", ResolveOutput(client),
        };

        if (!string.IsNullOrWhiteSpace(client.Namespace))
        {
            args.Add("--namespace");
            args.Add(client.Namespace);
        }

        args.AddRange(client.AdditionalArguments);
        return args;
    }

    /// <summary>
    /// Refitter writes a single file unless <c>--multiple-files</c> is passed, so a
    /// directory output needs a file name; otherwise it creates an extensionless file.
    /// </summary>
    private static string ResolveOutput(GenerationDefinition client)
    {
        var output = client.Output!;
        if (output.EndsWith(".cs", StringComparison.OrdinalIgnoreCase) ||
            client.AdditionalArguments.Contains("--multiple-files"))
        {
            return output;
        }

        var fileName = string.IsNullOrWhiteSpace(client.ClassName) ? "Client" : client.ClassName;
        return Path.Combine(output, fileName + ".cs");
    }
}
