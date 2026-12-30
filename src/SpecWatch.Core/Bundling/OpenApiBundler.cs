using System.Text;
using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using SpecWatch.Core.Sources;
using YamlDotNet.Core;

namespace SpecWatch.Core.Bundling;

/// <summary>
/// Merges an OpenAPI spec that is split across files into one self-contained JSON document.
/// Generators differ in how they resolve references to other files (Kiota silently produces
/// untyped code for some), so they are given a spec without any.
/// </summary>
internal sealed partial class OpenApiBundler(ReferenceLoader loader)
{
    private static readonly JsonSerializerOptions Output = new()
    {
        WriteIndented = true,
        NewLine = "\n",
        MaxDepth = SpecParser.MaxDepth * 4,
        Encoder = JavaScriptEncoder.UnsafeRelaxedJsonEscaping,
    };

    /// <summary>Loaded documents. Null means the source refused to load it.</summary>
    private readonly Dictionary<Uri, JsonNode?> _documents = [];

    /// <summary>Component name given to each referenced object.</summary>
    private readonly Dictionary<(string Section, Target Target), string> _names = [];

    /// <summary>Component sections of the merged document.</summary>
    private readonly Dictionary<string, JsonObject> _sections = new(StringComparer.Ordinal);

    private readonly HashSet<Target> _expanding = [];
    private JsonObject _result = [];
    private JsonObject _root = [];
    private Uri _rootLocation = null!;
    private bool _isSwagger2;

    /// <summary>An object inside a document, addressed by a decoded JSON pointer.</summary>
    private readonly record struct Target(Uri Document, string Pointer)
    {
        public Target Append(string key) =>
            this with { Pointer = $"{Pointer}/{key.Replace("~", "~0").Replace("/", "~1")}" };

        public override string ToString() => $"{Document}#{Pointer}";
    }

    public async Task<SpecBundle> BundleAsync(OpenApiFetchResult root)
    {
        var unchanged = new SpecBundle { Content = root.Content, Warnings = loader.Warnings };

        // Leave the usual single-file spec alone, byte for byte.
        if (!ExternalReference().IsMatch(Encoding.UTF8.GetString(root.Content)))
        {
            return unchanged;
        }

        try
        {
            if (SpecParser.Parse(root.Content) is not JsonObject document)
            {
                return unchanged;
            }

            _root = document;
        }
        catch (Exception ex) when (ex is JsonException or YamlException)
        {
            // The generator reports an unreadable spec better than we can.
            return unchanged;
        }

        _rootLocation = root.Location;
        _documents[_rootLocation] = _root;
        _isSwagger2 = _root.ContainsKey("swagger");

        await MergeAsync().ConfigureAwait(false);

        return _documents.Values.Count(d => d is not null) == 1
            ? unchanged
            : new SpecBundle
            {
                Content = Encoding.UTF8.GetBytes(_result.ToJsonString(Output) + "\n"),
                Warnings = loader.Warnings,
            };
    }

    private async Task MergeAsync()
    {
        var components = await ReadComponentsAsync().ConfigureAwait(false);

        foreach (var (key, value) in _root)
        {
            if (key == "components" && !_isSwagger2)
            {
                MoveToEnd(key, ComponentsOutput());
            }
            else if (_isSwagger2 && Swagger2Sections.ContainsKey(key))
            {
                MoveToEnd(key, SectionOutput(Swagger2Sections[key]));
            }
            else
            {
                _result[key] = await CopyAsync(value, _rootLocation, OpenApiNodeKind.Document.Child(key))
                    .ConfigureAwait(false);
            }
        }

        foreach (var (section, name, node, document) in components)
        {
            SectionOutput(section)[name] = await CopyAsync(node, document, Kind(section)).ConfigureAwait(false);
        }
    }

    /// <summary>
    /// Reads the spec's own components and reserves their names. A component that only points
    /// at another file takes that file's content, so the object keeps the name the author chose.
    /// </summary>
    private async Task<List<(string Section, string Name, JsonNode? Node, Uri Document)>> ReadComponentsAsync()
    {
        var found = new List<(string, string, JsonNode?, Uri)>();
        var rootTarget = new Target(_rootLocation, "");
        var parent = _root;
        if (!_isSwagger2)
        {
            if (_root["components"] is null)
            {
                return found;
            }

            (var node, rootTarget) = await FollowAsync(_root["components"], rootTarget.Append("components"))
                .ConfigureAwait(false);
            parent = node as JsonObject ?? [];
        }

        foreach (var (key, value) in parent)
        {
            var section = _isSwagger2 ? Swagger2Sections.GetValueOrDefault(key) : key;
            if (section is null || !OpenApiNodeKind.Sections.ContainsKey(section))
            {
                if (!_isSwagger2)
                {
                    // Extensions and sections we do not know.
                    ComponentsOutput()[key] = value?.DeepClone();
                }

                continue;
            }

            var (map, mapTarget) = await FollowAsync(value, rootTarget.Append(key)).ConfigureAwait(false);
            foreach (var (name, entry) in map as JsonObject ?? [])
            {
                var entryTarget = mapTarget.Append(name);
                var (content, target) = await FollowAsync(entry, entryTarget).ConfigureAwait(false);
                SectionOutput(section)[name] = null;
                _names.TryAdd((section, entryTarget), name);

                // If another component already has this content, stay a reference to it.
                found.Add(_names.TryAdd((section, target), name) || target == entryTarget
                    ? (section, name, content, target.Document)
                    : (section, name, entry, entryTarget.Document));
            }
        }

        return found;
    }

    /// <summary>Copies a node, making every reference in it point inside the merged document.</summary>
    private async Task<JsonNode?> CopyAsync(JsonNode? node, Uri document, OpenApiNodeKind? kind)
    {
        switch (node)
        {
            case JsonObject when kind == OpenApiNodeKind.DiscriminatorMapping:
                return await CopyMappingAsync((JsonObject)node, document).ConfigureAwait(false);

            case JsonObject reference when kind is not null && ReferenceIn(reference) is { } value:
                return await CopyReferenceAsync(reference, value, document, kind).ConfigureAwait(false);

            case JsonObject source when kind is not null:
                var copy = new JsonObject();
                foreach (var (key, child) in source)
                {
                    copy[key] = await CopyAsync(child, document, kind.Child(key)).ConfigureAwait(false);
                }

                return copy;

            case JsonArray items when kind is not null:
                var list = new JsonArray();
                foreach (var item in items)
                {
                    // "items" can be a list of schemas, in which case the entries have the same kind.
                    list.Add(await CopyAsync(item, document, kind.Section is null ? kind.Child("") : kind)
                        .ConfigureAwait(false));
                }

                return list;

            default:
                return node?.DeepClone();
        }
    }

    private async Task<JsonNode?> CopyReferenceAsync(
        JsonObject reference, string value, Uri document, OpenApiNodeKind kind)
    {
        var target = Resolve(value, document);
        var section = SectionFor(kind);
        JsonObject copy = [];

        if (target.Document == _rootLocation && !_names.ContainsKey((section ?? "", target)))
        {
            copy["$ref"] = "#" + EncodePointer(target.Pointer);
        }
        else if (await LoadAsync(target.Document).ConfigureAwait(false) is null)
        {
            copy["$ref"] = target.Document.IsFile ? value : $"{target.Document.AbsoluteUri}#{EncodePointer(target.Pointer)}";
        }
        else if (section is not null)
        {
            copy["$ref"] = await ShareAsync(target, section).ConfigureAwait(false);
        }
        else
        {
            if (!_expanding.Add(target))
            {
                throw new SourceFetchException($"'{target}' references itself.");
            }

            var (content, contentTarget) = await FollowAsync(reference, new Target(document, "")).ConfigureAwait(false);
            copy = await CopyAsync(content, contentTarget.Document, kind).ConfigureAwait(false) as JsonObject ?? [];
            _expanding.Remove(target);
        }

        foreach (var (key, sibling) in reference)
        {
            if (key != "$ref" && !copy.ContainsKey(key))
            {
                copy[key] = await CopyAsync(sibling, document, kind.Child(key)).ConfigureAwait(false);
            }
        }

        return copy;
    }

    private async Task<JsonNode> CopyMappingAsync(JsonObject mapping, Uri document)
    {
        var copy = new JsonObject();
        foreach (var (key, node) in mapping)
        {
            copy[key] = node?.DeepClone();
            if (node is not JsonValue json || !json.TryGetValue(out string? value))
            {
                continue;
            }

            // A value is either a reference or the name of a schema in the same document.
            var isReference = value.Contains('/') || value.Contains('#') || SpecFileName().IsMatch(value);
            var target = isReference
                ? Resolve(value, document)
                : new Target(document, "/components/schemas").Append(value);
            if (target.Document == _rootLocation ||
                (!isReference && Find(_documents[document], target.Pointer) is null) ||
                await LoadAsync(target.Document).ConfigureAwait(false) is null)
            {
                continue;
            }

            copy[key] = await ShareAsync(target, "schemas").ConfigureAwait(false);
        }

        return copy;
    }

    /// <summary>Adds an object to the merged document's components and returns a reference to it.</summary>
    private async Task<string> ShareAsync(Target requested, string section)
    {
        var start = Find(_documents[requested.Document], requested.Pointer) ?? throw NotFound(requested);
        var (content, target) = _names.ContainsKey((section, requested))
            ? (start, requested)
            : await FollowAsync(start, requested).ConfigureAwait(false);

        if (!_names.TryGetValue((section, target), out var name))
        {
            name = UniqueName(target, section);
            _names[(section, target)] = name;

            // Reserve the name first: the object may refer to itself.
            SectionOutput(section)[name] = null;
            SectionOutput(section)[name] =
                await CopyAsync(content, target.Document, Kind(section)).ConfigureAwait(false);
        }

        _names[(section, requested)] = name;
        var path = _isSwagger2 ? Swagger2Sections.First(s => s.Value == section).Key : $"components/{section}";
        return $"#/{path}/{EncodePointer(name.Replace("~", "~0").Replace("/", "~1"))}";
    }

    /// <summary>Follows references into other files until it reaches an actual object.</summary>
    private async Task<(JsonNode? Node, Target Target)> FollowAsync(JsonNode? node, Target target)
    {
        var visited = new HashSet<Target>();
        while (node is JsonObject reference && ReferenceIn(reference) is { } value)
        {
            var next = Resolve(value, target.Document);

            // References within the main document stay references.
            if (next.Document == _rootLocation && target.Document == _rootLocation)
            {
                break;
            }

            if (await LoadAsync(next.Document).ConfigureAwait(false) is not { } document)
            {
                break;
            }

            if (!visited.Add(next))
            {
                throw new SourceFetchException($"'{next}' references itself.");
            }

            node = Find(document, next.Pointer) ?? throw NotFound(next);
            target = next;
        }

        return (node, target);
    }

    private async Task<JsonNode?> LoadAsync(Uri location)
    {
        if (_documents.TryGetValue(location, out var document))
        {
            return document;
        }

        var content = await loader.LoadAsync(location).ConfigureAwait(false);
        try
        {
            document = content is null
                ? null
                : SpecParser.Parse(content) ?? throw new SourceFetchException($"'{location}' is empty.");
        }
        catch (Exception ex) when (ex is JsonException or YamlException)
        {
            throw new SourceFetchException($"'{location}' is not valid JSON or YAML: {ex.Message}", ex);
        }

        return _documents[location] = document;
    }

    private static Target Resolve(string reference, Uri document)
    {
        var parts = reference.Split('#', 2);
        var location = document;
        if (parts[0].Length > 0 && !Uri.TryCreate(document, parts[0], out location))
        {
            throw new SourceFetchException($"'{document}' has an invalid reference '{reference}'.");
        }

        return new Target(location!, parts.Length == 2 ? Uri.UnescapeDataString(parts[1]) : "");
    }

    private static JsonNode? Find(JsonNode? node, string pointer)
    {
        if (pointer.Length == 0 || pointer == "/")
        {
            return node;
        }

        if (pointer[0] != '/')
        {
            return null;
        }

        foreach (var part in pointer[1..].Split('/'))
        {
            var key = part.Replace("~1", "/").Replace("~0", "~");
            node = node switch
            {
                JsonObject value => value[key],
                JsonArray list when int.TryParse(key, out var index) && index >= 0 && index < list.Count => list[index],
                _ => null,
            };
        }

        return node;
    }

    private string UniqueName(Target target, string section)
    {
        var pointerName = target.Pointer.Split('/')[^1].Replace("~1", "/").Replace("~0", "~");
        var source = pointerName.Length > 0
            ? pointerName
            : Path.GetFileNameWithoutExtension(Uri.UnescapeDataString(target.Document.Segments[^1]));
        var stem = InvalidNameCharacters().Replace(source, "_");
        stem = stem.Length == 0 ? "Shared" : stem;

        var name = stem;
        for (var i = 2; SectionOutput(section).ContainsKey(name); i++)
        {
            name = $"{stem}_{i}";
        }

        return name;
    }

    /// <summary>Keeps the author's order for a property that was already created.</summary>
    private void MoveToEnd(string key, JsonObject value)
    {
        _result.Remove(key);
        _result[key] = value;
    }

    private JsonObject ComponentsOutput()
    {
        if (_result["components"] is not JsonObject components)
        {
            _result["components"] = components = [];
        }

        return components;
    }

    private JsonObject SectionOutput(string section)
    {
        var parent = _isSwagger2 ? _result : ComponentsOutput();
        var key = _isSwagger2 ? Swagger2Sections.First(s => s.Value == section).Key : section;
        if (!_sections.TryGetValue(section, out var output))
        {
            _sections[section] = output = [];
        }

        if (output.Parent is null)
        {
            parent[key] = output;
        }

        return output;
    }

    private string? SectionFor(OpenApiNodeKind kind) =>
        _isSwagger2 && !Swagger2Sections.ContainsValue(kind.Section ?? "") ? null : kind.Section;

    private static OpenApiNodeKind Kind(string section) => OpenApiNodeKind.Sections[section];

    private static readonly Dictionary<string, string> Swagger2Sections = new(StringComparer.Ordinal)
    {
        ["definitions"] = "schemas",
        ["parameters"] = "parameters",
        ["responses"] = "responses",
    };

    private static string? ReferenceIn(JsonObject node) =>
        node["$ref"] is JsonValue json && json.TryGetValue(out string? value) ? value : null;

    /// <summary>Escapes a JSON pointer for use in a URL fragment.</summary>
    private static string EncodePointer(string pointer) =>
        string.Join('/', pointer.Split('/').Select(Uri.EscapeDataString)).Replace("%24", "$");

    private static SourceFetchException NotFound(Target target) =>
        new($"The spec references '{target}', which does not exist.");

    [GeneratedRegex("""\$ref["']?\s*:\s*["']?[^#"'\s]""")]
    private static partial Regex ExternalReference();

    [GeneratedRegex(@"\.(json|ya?ml)$", RegexOptions.IgnoreCase)]
    private static partial Regex SpecFileName();

    [GeneratedRegex("[^A-Za-z0-9._-]")]
    private static partial Regex InvalidNameCharacters();
}
