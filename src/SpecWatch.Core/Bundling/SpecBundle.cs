namespace SpecWatch.Core.Bundling;

/// <summary>A spec together with everything it references, ready to be stored as a snapshot.</summary>
public sealed class SpecBundle
{
    /// <summary>The main document.</summary>
    public required byte[] Content { get; init; }

    /// <summary>
    /// Documents stored next to the main one, by file name. Used for WSDL; split OpenAPI
    /// specs are merged into <see cref="Content"/> instead.
    /// </summary>
    public IReadOnlyDictionary<string, byte[]> References { get; init; } = new Dictionary<string, byte[]>();

    /// <summary>Non-fatal problems, such as references that were not followed.</summary>
    public IReadOnlyList<string> Warnings { get; init; } = [];
}
