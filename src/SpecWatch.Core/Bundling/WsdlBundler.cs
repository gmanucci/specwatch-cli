using System.Xml;
using System.Xml.Linq;
using SpecWatch.Core.Sources;

namespace SpecWatch.Core.Bundling;

/// <summary>
/// Collects the WSDL and XSD documents that a WSDL imports, and points each import at the
/// stored copy. The documents stay separate because they can have different namespaces.
/// </summary>
internal sealed class WsdlBundler(ReferenceLoader loader)
{
    private static readonly XNamespace Wsdl = "http://schemas.xmlsoap.org/wsdl/";
    private static readonly XNamespace Xsd = "http://www.w3.org/2001/XMLSchema";

    private readonly Dictionary<Uri, string?> _names = [];
    private readonly HashSet<string> _usedNames = new(StringComparer.OrdinalIgnoreCase);
    private readonly Dictionary<string, byte[]> _references = new(StringComparer.Ordinal);
    private string _prefix = "";

    public async Task<SpecBundle> BundleAsync(OpenApiFetchResult root, string snapshotFileName)
    {
        var document = Parse(root.Content, root.Location);
        var pending = new Queue<(XDocument Document, Uri Location, string Name)>();
        _prefix = SpecSnapshot.ReferencePrefix(snapshotFileName);
        _names[root.Location] = snapshotFileName;

        await RewriteImportsAsync(document, root.Location, pending).ConfigureAwait(false);
        while (pending.TryDequeue(out var next))
        {
            await RewriteImportsAsync(next.Document, next.Location, pending).ConfigureAwait(false);
            _references[next.Name] = Serialize(next.Document);
        }

        return new SpecBundle
        {
            // Keep a single-file WSDL byte for byte.
            Content = _references.Count == 0 ? root.Content : Serialize(document),
            References = _references,
            Warnings = loader.Warnings,
        };
    }

    private async Task RewriteImportsAsync(
        XDocument document, Uri location, Queue<(XDocument, Uri, string)> pending)
    {
        foreach (var attribute in ImportLocations(document).ToList())
        {
            if (!Uri.TryCreate(location, attribute.Value.Trim(), out var target))
            {
                throw new SourceFetchException($"'{location}' has an invalid import location '{attribute.Value}'.");
            }

            if (!_names.TryGetValue(target, out var name))
            {
                var content = await loader.LoadAsync(target).ConfigureAwait(false);
                if (content is not null)
                {
                    var imported = Parse(content, target);
                    name = UniqueName(target, imported);
                    pending.Enqueue((imported, target, name));
                }

                _names[target] = name;
            }

            // Imports that were not followed keep working if they were absolute.
            attribute.Value = name ?? target.AbsoluteUri;
        }
    }

    private static IEnumerable<XAttribute> ImportLocations(XDocument document) =>
        from element in document.Descendants()
        let attribute =
            element.Name == Wsdl + "import" ? element.Attribute("location")
            : element.Name == Xsd + "import" || element.Name == Xsd + "include" || element.Name == Xsd + "redefine"
                ? element.Attribute("schemaLocation")
                : null
        where attribute is not null && !string.IsNullOrWhiteSpace(attribute.Value)
        select attribute;

    private string UniqueName(Uri location, XDocument document)
    {
        // Services often use a query, e.g. "service.svc?xsd=xsd0".
        var last = Uri.UnescapeDataString(location.Segments[^1].Trim('/') + location.Query);
        var stem = new string([.. last.Select(c => char.IsAsciiLetterOrDigit(c) || c is '.' or '-' ? c : '_')]);
        var extension = document.Root!.Name.Namespace == Xsd ? ".xsd" : ".wsdl";
        if (stem.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
        {
            stem = stem[..^extension.Length];
        }

        var name = _prefix + stem + extension;
        for (var i = 2; !_usedNames.Add(name); i++)
        {
            name = $"{_prefix}{stem}-{i}{extension}";
        }

        return name;
    }

    private static XDocument Parse(byte[] content, Uri location)
    {
        // The document is untrusted: no DTDs and no external entities.
        var settings = new XmlReaderSettings { DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null };
        try
        {
            using var reader = XmlReader.Create(new MemoryStream(content), settings);
            return XDocument.Load(reader, LoadOptions.PreserveWhitespace);
        }
        catch (XmlException ex)
        {
            throw new SourceFetchException($"'{location}' is not a valid XML document: {ex.Message}", ex);
        }
    }

    private static byte[] Serialize(XDocument document)
    {
        var settings = new XmlWriterSettings
        {
            Encoding = new System.Text.UTF8Encoding(encoderShouldEmitUTF8Identifier: false),
            NewLineHandling = NewLineHandling.None,
        };
        using var stream = new MemoryStream();
        using (var writer = XmlWriter.Create(stream, settings))
        {
            document.Save(writer);
        }

        return stream.ToArray();
    }
}
