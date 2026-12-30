using System.Security.Cryptography;
using System.Text;
using SpecWatch.Core.Bundling;

namespace SpecWatch.Core.ChangeDetection;

/// <summary>
/// Sprint 1/2 change detection using a raw SHA-256 hash of the spec bytes
/// (see AGENTS.md, Section 11.1). If the snapshot does not exist, the spec is
/// considered changed.
/// </summary>
public sealed class HashSpecChangeDetector : ISpecChangeDetector
{
    public string Mode => "hash";

    public SpecChangeResult Detect(SpecBundle latest, string snapshotPath)
    {
        ArgumentNullException.ThrowIfNull(latest);
        ArgumentException.ThrowIfNullOrWhiteSpace(snapshotPath);

        var latestHash = ComputeHash(latest.Content, latest.References);

        if (!File.Exists(snapshotPath))
        {
            return new SpecChangeResult
            {
                Changed = true,
                SnapshotExisted = false,
                PreviousHash = null,
                LatestHash = latestHash,
            };
        }

        var snapshotBytes = File.ReadAllBytes(snapshotPath);
        var previousHash = ComputeHash(
            snapshotBytes,
            SpecSnapshot.ReferencePaths(snapshotPath).ToDictionary(path => Path.GetFileName(path), File.ReadAllBytes));

        return new SpecChangeResult
        {
            Changed = !string.Equals(previousHash, latestHash, StringComparison.Ordinal),
            SnapshotExisted = true,
            PreviousHash = previousHash,
            LatestHash = latestHash,
        };
    }

    private static string ComputeHash(byte[] content, IReadOnlyDictionary<string, byte[]> references)
    {
        var hash = ComputeHash(content);
        if (references.Count == 0)
        {
            return hash;
        }

        // Hash the list of file hashes, so that adding or removing a file also counts.
        var lines = references
            .OrderBy(r => r.Key, StringComparer.Ordinal)
            .Select(r => $"{ComputeHash(r.Value)} {r.Key}");
        return ComputeHash(Encoding.UTF8.GetBytes(string.Join('\n', lines.Prepend(hash))));
    }

    /// <summary>Computes the lowercase hex SHA-256 hash of the given bytes.</summary>
    public static string ComputeHash(byte[] content)
    {
        var hash = SHA256.HashData(content);
        return Convert.ToHexStringLower(hash);
    }
}
