namespace SpecWatch.Core.Bundling;

/// <summary>
/// The kind of object at a position in an OpenAPI document. It tells which <c>$ref</c>s are
/// real references (and not, say, example data) and where a referenced object belongs.
/// </summary>
internal sealed class OpenApiNodeKind
{
    private readonly Dictionary<string, OpenApiNodeKind> _children = new(StringComparer.Ordinal);
    private OpenApiNodeKind? _anyChild;

    /// <summary>Component section for shared objects, or null if references are replaced by the object.</summary>
    public string? Section { get; private init; }

    public static OpenApiNodeKind Document { get; } = new();

    /// <summary>Kinds of the reusable objects, by component section.</summary>
    public static IReadOnlyDictionary<string, OpenApiNodeKind> Sections { get; }

    /// <summary>The <c>discriminator.mapping</c> object, whose values can be references.</summary>
    public static OpenApiNodeKind DiscriminatorMapping { get; } = new();

    public static OpenApiNodeKind Schema { get; } = new() { Section = "schemas" };

    /// <summary>The kind of a property or array item, or null when it holds no references.</summary>
    public OpenApiNodeKind? Child(string key) => _children.GetValueOrDefault(key) ?? _anyChild;

    /// <summary>A map from names, or a list, whose entries all have the given kind.</summary>
    public static OpenApiNodeKind CollectionOf(OpenApiNodeKind item) => new() { _anyChild = item };

    static OpenApiNodeKind()
    {
        var response = new OpenApiNodeKind { Section = "responses" };
        var parameter = new OpenApiNodeKind { Section = "parameters" };
        var requestBody = new OpenApiNodeKind { Section = "requestBodies" };
        var header = new OpenApiNodeKind { Section = "headers" };
        var example = new OpenApiNodeKind { Section = "examples" };
        var link = new OpenApiNodeKind { Section = "links" };
        var callback = new OpenApiNodeKind { Section = "callbacks" };
        var securityScheme = new OpenApiNodeKind { Section = "securitySchemes" };
        var pathItem = new OpenApiNodeKind();
        var operation = new OpenApiNodeKind();
        var mediaType = new OpenApiNodeKind();
        var encoding = new OpenApiNodeKind();
        var discriminator = new OpenApiNodeKind();

        Schema.Add(CollectionOf(Schema),
            "properties", "patternProperties", "dependentSchemas", "$defs", "definitions",
            "allOf", "anyOf", "oneOf", "prefixItems");
        Schema.Add(Schema,
            "items", "additionalProperties", "additionalItems", "not", "if", "then", "else", "contains",
            "propertyNames", "unevaluatedItems", "unevaluatedProperties", "contentSchema");
        Schema.Add(discriminator, "discriminator");
        discriminator.Add(DiscriminatorMapping, "mapping");

        mediaType.Add(Schema, "schema", "itemSchema");
        mediaType.Add(CollectionOf(example), "examples");
        mediaType.Add(CollectionOf(encoding), "encoding");
        encoding.Add(CollectionOf(header), "headers");

        foreach (var kind in new[] { parameter, header })
        {
            kind.Add(Schema, "schema", "items");
            kind.Add(CollectionOf(mediaType), "content");
            kind.Add(CollectionOf(example), "examples");
        }

        requestBody.Add(CollectionOf(mediaType), "content");
        response.Add(CollectionOf(mediaType), "content");
        response.Add(CollectionOf(header), "headers");
        response.Add(CollectionOf(link), "links");
        response.Add(Schema, "schema");

        operation.Add(CollectionOf(parameter), "parameters");
        operation.Add(requestBody, "requestBody");
        operation.Add(CollectionOf(response), "responses");
        operation.Add(CollectionOf(callback), "callbacks");
        callback._anyChild = pathItem;
        pathItem.Add(CollectionOf(parameter), "parameters");
        pathItem.Add(operation, "get", "put", "post", "delete", "options", "head", "patch", "trace", "query");

        Document.Add(CollectionOf(pathItem), "paths", "webhooks");

        var sections = new[]
        {
            Schema, response, parameter, requestBody, header, example, link, callback, securityScheme,
        }.ToDictionary(kind => kind.Section!);
        sections["pathItems"] = pathItem;
        Sections = sections;
    }

    private void Add(OpenApiNodeKind kind, params string[] keys)
    {
        foreach (var key in keys)
        {
            _children[key] = kind;
        }
    }
}
