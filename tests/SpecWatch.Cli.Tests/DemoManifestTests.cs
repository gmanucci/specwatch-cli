using SpecWatch.Core.Configuration;

namespace SpecWatch.Cli.Tests;

public class DemoManifestTests
{
    // Deliberately offline: the demo's live source is exercised by the SpecWatch workflow.
    [Fact]
    public void DemoManifest_IsValidAndOutputsIntoDemoProject()
    {
        var manifestPath = Path.Combine(RepositoryRoot(), ".github", "specwatch-demo.yml");

        var manifest = new ManifestLoader().LoadFromFile(manifestPath);
        var validation = new ManifestValidator().Validate(manifest);

        Assert.True(validation.IsValid, string.Join("; ", validation.Errors));
        var output = Path.GetFullPath(
            manifest.Apis.Single().Client!.Output!, Path.GetDirectoryName(manifestPath)!);
        Assert.True(File.Exists(Path.Combine(output, "..", "Petstore.csproj")));
    }

    private static string RepositoryRoot()
    {
        var directory = new DirectoryInfo(AppContext.BaseDirectory);
        while (directory is not null)
        {
            if (File.Exists(Path.Combine(directory.FullName, "SpecWatch.sln")))
            {
                return directory.FullName;
            }

            directory = directory.Parent;
        }

        throw new InvalidOperationException("Repository root not found from test base directory.");
    }
}
