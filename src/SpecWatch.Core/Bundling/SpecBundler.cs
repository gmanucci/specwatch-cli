using System.Text;
using SpecWatch.Core.Sources;

namespace SpecWatch.Core.Bundling;

/// <summary>
/// Collects the documents a spec references, so that a change in any of them is detected
/// and generators get a complete spec (see AGENTS.md, Section 7.3).
/// </summary>
public static class SpecBundler
{
    /// <param name="source">Where the spec came from. It decides which references may be loaded.</param>
    /// <param name="root">The fetched main document.</param>
    /// <param name="snapshotFileName">File name of the snapshot; names of stored references derive from it.</param>
    /// <param name="cancellationToken">Cancels loading.</param>
    public static Task<SpecBundle> BundleAsync(
        IOpenApiSource source,
        OpenApiFetchResult root,
        string snapshotFileName,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(root);

        var loader = new ReferenceLoader(source, cancellationToken);
        return IsXml(root.Content)
            ? new WsdlBundler(loader).BundleAsync(root, snapshotFileName)
            : new OpenApiBundler(loader).BundleAsync(root);
    }

    private static bool IsXml(byte[] content)
    {
        // Enough to skip a byte order mark (UTF-8 or UTF-16) and leading whitespace.
        using var reader = new StreamReader(new MemoryStream(content), Encoding.UTF8);
        int next;
        while ((next = reader.Read()) >= 0)
        {
            if (!char.IsWhiteSpace((char)next))
            {
                return next == '<';
            }
        }

        return false;
    }
}

/// <summary>Loads referenced documents through the source, with a limit on how many.</summary>
internal sealed class ReferenceLoader(IOpenApiSource source, CancellationToken cancellationToken)
{
    private const int MaxDocuments = 500;
    private int _count;

    /// <summary>Warnings for references that the source refused to load.</summary>
    public List<string> Warnings { get; } = [];

    /// <summary>Loads a document, or returns null if the source may not load it.</summary>
    public async Task<byte[]?> LoadAsync(Uri location)
    {
        if (++_count > MaxDocuments)
        {
            throw new SourceFetchException($"The spec references more than {MaxDocuments} documents.");
        }

        var content = await source.FetchReferenceAsync(location, cancellationToken).ConfigureAwait(false);
        if (content is null)
        {
            Warnings.Add(
                $"Reference '{location}' was not followed because it is outside the spec's own site or folder. " +
                "Changes to it are not detected.");
        }

        return content;
    }
}
