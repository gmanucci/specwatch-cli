namespace SpecWatch.Core.Bundling;

/// <summary>
/// The stored copy of a spec: the snapshot file, plus one <c>{snapshot}.ref.{name}</c> file
/// next to it for each referenced document.
/// </summary>
public sealed class SpecSnapshot
{
    private readonly byte[]? _content;
    private readonly IReadOnlyDictionary<string, byte[]> _references;

    private SpecSnapshot(byte[]? content, IReadOnlyDictionary<string, byte[]> references)
    {
        _content = content;
        _references = references;
    }

    /// <summary>File name prefix of the documents stored with the given snapshot.</summary>
    public static string ReferencePrefix(string snapshotFileName) => snapshotFileName + ".ref.";

    /// <summary>Paths of the referenced documents stored with a snapshot, in a stable order.</summary>
    public static IReadOnlyList<string> ReferencePaths(string snapshotPath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(snapshotPath))!;
        if (!Directory.Exists(directory))
        {
            return [];
        }

        var prefix = ReferencePrefix(Path.GetFileName(snapshotPath));
        return [.. Directory.EnumerateFiles(directory)
            .Where(path => Path.GetFileName(path).StartsWith(prefix, StringComparison.Ordinal))
            .Order(StringComparer.Ordinal)];
    }

    /// <summary>Reads the current snapshot, so it can be restored later.</summary>
    public static SpecSnapshot Read(string snapshotPath) => new(
        File.Exists(snapshotPath) ? File.ReadAllBytes(snapshotPath) : null,
        ReferencePaths(snapshotPath).ToDictionary(path => Path.GetFileName(path), File.ReadAllBytes));

    /// <summary>Stores a bundle as the snapshot, removing references it no longer has.</summary>
    public static void Write(string snapshotPath, SpecBundle bundle) =>
        new SpecSnapshot(bundle.Content, bundle.References).WriteTo(snapshotPath);

    /// <summary>Makes the files on disk match this snapshot.</summary>
    public void WriteTo(string snapshotPath)
    {
        var directory = Path.GetDirectoryName(Path.GetFullPath(snapshotPath))!;
        Directory.CreateDirectory(directory);

        foreach (var path in ReferencePaths(snapshotPath))
        {
            if (!_references.ContainsKey(Path.GetFileName(path)))
            {
                File.Delete(path);
            }
        }

        foreach (var (name, content) in _references)
        {
            File.WriteAllBytes(Path.Combine(directory, name), content);
        }

        if (_content is null)
        {
            File.Delete(snapshotPath);
        }
        else
        {
            File.WriteAllBytes(snapshotPath, _content);
        }
    }
}
