using SpecWatch.Core.Configuration;

namespace SpecWatch.Core.Sources;

/// <summary>
/// Reads an OpenAPI document from a local repository file
/// (see AGENTS.md, Section 4.1).
/// </summary>
public sealed class LocalFileOpenApiSource : IOpenApiSource
{
    private readonly string _path;
    private readonly string _baseDirectory;

    /// <summary>
    /// Creates a local file source.
    /// </summary>
    /// <param name="path">The spec file path, possibly relative to <paramref name="baseDirectory"/>.</param>
    /// <param name="baseDirectory">Directory used to resolve relative paths (defaults to the current directory).</param>
    public LocalFileOpenApiSource(string path, string? baseDirectory = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(path);
        _path = path;
        _baseDirectory = baseDirectory ?? Directory.GetCurrentDirectory();
    }

    public string Description => $"file:{_path}";

    public Task<OpenApiFetchResult> FetchAsync(CancellationToken cancellationToken = default)
    {
        var resolved = ResolvedPath;
        return Task.FromResult(new OpenApiFetchResult
        {
            Content = Read(resolved, _path),
            Location = new Uri(resolved),
            SourceDescription = Description,
        });
    }

    /// <summary>Loads files under the base directory or the spec's own directory only.</summary>
    public Task<byte[]?> FetchReferenceAsync(Uri location, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(location);

        if (!location.IsFile || location.IsUnc)
        {
            return Task.FromResult<byte[]?>(null);
        }

        var path = Path.GetFullPath(location.LocalPath);
        return Task.FromResult(
            IsUnder(path, Path.GetFullPath(_baseDirectory)) || IsUnder(path, Path.GetDirectoryName(ResolvedPath)!)
                ? Read(path, path)
                : null);
    }

    private string ResolvedPath => Path.GetFullPath(_path, Path.GetFullPath(_baseDirectory));

    private static bool IsUnder(string path, string directory)
    {
        var relative = Path.GetRelativePath(directory, path);
        return !Path.IsPathRooted(relative) &&
               relative != ".." &&
               !relative.StartsWith(".." + Path.DirectorySeparatorChar, StringComparison.Ordinal);
    }

    private static byte[] Read(string path, string displayPath)
    {
        if (!File.Exists(path))
        {
            throw new SourceFetchException($"OpenAPI spec file not found: '{displayPath}'.");
        }

        try
        {
            return File.ReadAllBytes(path);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            throw new SourceFetchException($"Failed to read OpenAPI spec file '{displayPath}': {ex.Message}", ex);
        }
    }
}
