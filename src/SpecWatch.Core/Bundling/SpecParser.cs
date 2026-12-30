using System.Globalization;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using YamlDotNet.Core;
using YamlDotNet.RepresentationModel;

namespace SpecWatch.Core.Bundling;

/// <summary>Reads JSON or YAML into JSON nodes. Input is untrusted, so depth and size are limited.</summary>
internal static partial class SpecParser
{
    public const int MaxDepth = 256;

    /// <summary>Guards against YAML aliases that expand exponentially.</summary>
    private const int MaxNodes = 5_000_000;

    /// <exception cref="JsonException">The JSON is invalid.</exception>
    /// <exception cref="YamlException">The YAML is invalid.</exception>
    public static JsonNode? Parse(byte[] content)
    {
        using var reader = new StreamReader(new MemoryStream(content));
        var text = reader.ReadToEnd();

        if (text.AsSpan().TrimStart() is ['{' or '[', ..])
        {
            try
            {
                var node = JsonNode.Parse(text, documentOptions: new JsonDocumentOptions { MaxDepth = MaxDepth });
                ReadAll(node);
                return node;
            }
            catch (Exception ex) when (ex is JsonException or ArgumentException)
            {
                // YAML can also start with a brace.
            }
        }

        var stream = new YamlStream();
        stream.Load(new StringReader(text));
        var count = 0;
        return stream.Documents.Count == 0 ? null : Convert(stream.Documents[0].RootNode, 0, ref count);
    }

    /// <summary>JSON nodes are read lazily and only then throw on duplicate properties.</summary>
    private static void ReadAll(JsonNode? node)
    {
        if (node is JsonObject properties)
        {
            foreach (var (_, value) in properties)
            {
                ReadAll(value);
            }
        }
        else if (node is JsonArray items)
        {
            foreach (var item in items)
            {
                ReadAll(item);
            }
        }
    }

    private static JsonNode? Convert(YamlNode node, int depth, ref int count)
    {
        if (depth > MaxDepth || ++count > MaxNodes)
        {
            throw new YamlException(node.Start, node.End, "The document is too large or too deeply nested.");
        }

        switch (node)
        {
            case YamlMappingNode mapping:
                var result = new JsonObject();
                foreach (var (key, value) in mapping.Children)
                {
                    result[(key as YamlScalarNode)?.Value ?? key.ToString()] = Convert(value, depth + 1, ref count);
                }

                return result;

            case YamlSequenceNode sequence:
                var list = new JsonArray();
                foreach (var item in sequence.Children)
                {
                    list.Add(Convert(item, depth + 1, ref count));
                }

                return list;

            case YamlScalarNode { Style: ScalarStyle.Plain or ScalarStyle.Any } scalar:
                return ConvertPlain(scalar.Value ?? "");

            default:
                return JsonValue.Create((node as YamlScalarNode)?.Value);
        }
    }

    /// <summary>Applies the YAML 1.2 rules for unquoted values.</summary>
    private static JsonNode? ConvertPlain(string value) => value switch
    {
        "" or "~" or "null" or "Null" or "NULL" => null,
        "true" or "True" or "TRUE" => JsonValue.Create(true),
        "false" or "False" or "FALSE" => JsonValue.Create(false),

        // Parsing keeps the digits as written, whatever the size or precision.
        _ when JsonNumber().IsMatch(value) => JsonNode.Parse(value),
        _ when YamlNumber().IsMatch(value) &&
               double.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out var number) =>
            JsonValue.Create(number),
        _ => JsonValue.Create(value),
    };

    [GeneratedRegex(@"^-?(0|[1-9][0-9]*)(\.[0-9]+)?([eE][-+]?[0-9]+)?$")]
    private static partial Regex JsonNumber();

    [GeneratedRegex(@"^[-+]?(\.[0-9]+|[0-9]+(\.[0-9]*)?)([eE][-+]?[0-9]+)?$")]
    private static partial Regex YamlNumber();
}
