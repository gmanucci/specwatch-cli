using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using SpecWatch.Core.Bundling;
using SpecWatch.Core.Configuration;
using SpecWatch.Core.Sources;
using SpecWatch.Core.Tests.Sources;

namespace SpecWatch.Core.Tests.Bundling;

public sealed class SpecBundlerTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "specwatch-bundle-" + Guid.NewGuid().ToString("N"));

    public SpecBundlerTests() => Directory.CreateDirectory(Path.Combine(_root, "repo"));

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private void Save(string path, string content)
    {
        var full = Path.Combine(_root, "repo", path);
        Directory.CreateDirectory(Path.GetDirectoryName(full)!);
        File.WriteAllText(full, content);
    }

    private async Task<SpecBundle> Bundle(string path)
    {
        var source = new LocalFileOpenApiSource(path, Path.Combine(_root, "repo"));
        return await SpecBundler.BundleAsync(source, await source.FetchAsync(), "snap" + Path.GetExtension(path));
    }

    private static string Text(SpecBundle bundle) => Encoding.UTF8.GetString(bundle.Content);

    private static string Spec(string schemaRef, string rest = "") => $$"""
        openapi: 3.0.3
        info: {title: Pets, version: "1.0"}
        paths:
          /pets:
            get:
              responses:
                "200":
                  description: ok
                  content:
                    application/json:
                      schema: {$ref: '{{schemaRef}}'}
        {{rest}}
        """;

    private static JsonNode ResponseSchema(JsonNode json) =>
        json["paths"]!["/pets"]!["get"]!["responses"]!["200"]!["content"]!["application/json"]!["schema"]!;

    [Theory]
    [InlineData("#/components/schemas/Pet")]
    [InlineData("missing-because-it-is-only-an-example")]
    public async Task OpenApi_WithoutOtherFiles_IsKeptByteForByte(string value)
    {
        var spec = value.StartsWith('#')
            ? Spec(value, "components: {schemas: {Pet: {type: object}}}")
            : $"openapi: 3.0.3\npaths: {{}}\ncomponents: {{schemas: {{Pet: {{example: {{$ref: {value}}}}}}}}}\n";
        Save("spec.yaml", spec);

        Assert.Equal(spec, Text(await Bundle("spec.yaml")));
    }

    [Fact]
    public async Task OpenApi_NestedAndCircularFiles_AreMerged()
    {
        Save("spec.yaml", Spec("models/pet.yaml#/Pet"));
        Save("models/pet.yaml", "Pet: {type: object, properties: {owner: {$ref: owner.json}, code: {type: string, example: '007'}}}");
        Save("models/owner.json", """{"type":"object","properties":{"pets":{"type":"array","items":{"$ref":"pet.yaml#/Pet"}}}}""");

        var json = JsonNode.Parse(Text(await Bundle("spec.yaml")))!;

        Assert.Equal("#/components/schemas/Pet", (string?)ResponseSchema(json)["$ref"]);
        var schemas = json["components"]!["schemas"]!;
        Assert.Equal("#/components/schemas/owner", (string?)schemas["Pet"]!["properties"]!["owner"]!["$ref"]);
        Assert.Equal("#/components/schemas/Pet", (string?)schemas["owner"]!["properties"]!["pets"]!["items"]!["$ref"]);
        Assert.Equal("007", (string?)schemas["Pet"]!["properties"]!["code"]!["example"]);
        Assert.Equal("1.0", (string?)json["info"]!["version"]);
    }

    [Fact]
    public async Task OpenApi_NameClash_KeepsBothSchemas()
    {
        Save("spec.yaml", Spec("other.yaml#/Pet", "components: {schemas: {Pet: {type: string}}}"));
        Save("other.yaml", "Pet: {type: integer}");

        var json = JsonNode.Parse(Text(await Bundle("spec.yaml")))!;

        Assert.Equal("#/components/schemas/Pet_2", (string?)ResponseSchema(json)["$ref"]);
        Assert.Equal("string", (string?)json["components"]!["schemas"]!["Pet"]!["type"]);
        Assert.Equal("integer", (string?)json["components"]!["schemas"]!["Pet_2"]!["type"]);
    }

    [Fact]
    public async Task OpenApi_ComponentPointingAtFile_KeepsItsName()
    {
        Save("spec.yaml", Spec("#/components/schemas/Pet", "components: {schemas: {Pet: {$ref: a.yaml}, Dog: {$ref: a.yaml}}}"));
        Save("a.yaml", "type: object");

        var schemas = JsonNode.Parse(Text(await Bundle("spec.yaml")))!["components"]!["schemas"]!;

        Assert.Equal("object", (string?)schemas["Pet"]!["type"]);
        Assert.Equal("#/components/schemas/Pet", (string?)schemas["Dog"]!["$ref"]);
    }

    [Fact]
    public async Task OpenApi_PathItemInFile_CanReferBackToMainDocument()
    {
        Save("spec.yaml", "openapi: 3.0.3\npaths: {/a: {$ref: paths/a.yaml}}\ncomponents: {schemas: {Pet: {type: object}}}\n");
        Save("paths/a.yaml", "get: {responses: {'200': {description: ok, content: {application/json: {schema: {$ref: '../spec.yaml#/components/schemas/Pet'}}}}}}");

        var json = JsonNode.Parse(Text(await Bundle("spec.yaml")))!;

        Assert.Equal(
            "#/components/schemas/Pet",
            (string?)json["paths"]!["/a"]!["get"]!["responses"]!["200"]!["content"]!["application/json"]!["schema"]!["$ref"]);
    }

    [Fact]
    public async Task OpenApi_Swagger2_UsesDefinitions()
    {
        Save("spec.yaml", "swagger: '2.0'\npaths: {/a: {get: {responses: {'200': {description: ok, schema: {$ref: 'm.yaml#/Pet'}}}}}}\ndefinitions: {Own: {type: string}}\n");
        Save("m.yaml", "Pet: {type: object}");

        var json = JsonNode.Parse(Text(await Bundle("spec.yaml")))!;

        Assert.Equal("#/definitions/Pet", (string?)json["paths"]!["/a"]!["get"]!["responses"]!["200"]!["schema"]!["$ref"]);
        Assert.Equal("object", (string?)json["definitions"]!["Pet"]!["type"]);
        Assert.Equal("string", (string?)json["definitions"]!["Own"]!["type"]);
    }

    [Theory]
    [InlineData("missing.yaml")]
    [InlineData("other.yaml#/Nope")]
    [InlineData("invalid.json")]
    public async Task OpenApi_BrokenReference_Throws(string reference)
    {
        Save("spec.yaml", Spec(reference));
        Save("other.yaml", "Pet: {type: object}");
        Save("invalid.json", """{"type":"object","type":"string"}""");

        await Assert.ThrowsAsync<SourceFetchException>(() => Bundle("spec.yaml"));
    }

    [Fact]
    public async Task OpenApi_FileOutsideRepository_IsNotRead()
    {
        File.WriteAllText(Path.Combine(_root, "secret.yaml"), "description: top-secret");
        Save("spec.yaml", Spec("../secret.yaml"));

        var bundle = await Bundle("spec.yaml");

        Assert.DoesNotContain("top-secret", Text(bundle));
        Assert.Contains("secret.yaml", Assert.Single(bundle.Warnings));
    }

    private const string Schema = """<xs:schema xmlns:xs="http://www.w3.org/2001/XMLSchema">{0}</xs:schema>""";

    private static string Wsdl(string schemaLocation) =>
        "<definitions xmlns=\"http://schemas.xmlsoap.org/wsdl/\"><types>" +
        string.Format(Schema, $"<xs:include schemaLocation=\"{schemaLocation}\"/>") + "</types></definitions>";

    [Fact]
    public async Task Wsdl_ImportsAreStoredFlatAndRewritten()
    {
        Save("calc.wsdl", Wsdl("a/types.xsd"));
        Save("a/types.xsd", string.Format(Schema, "<xs:include schemaLocation='../b/types.xsd'/>"));
        Save("b/types.xsd", string.Format(Schema, "<xs:include schemaLocation='../a/types.xsd'/>"));

        var bundle = await Bundle("calc.wsdl");

        Assert.Equal(["snap.wsdl.ref.types-2.xsd", "snap.wsdl.ref.types.xsd"], bundle.References.Keys.Order(StringComparer.Ordinal));
        Assert.Contains("schemaLocation=\"snap.wsdl.ref.types.xsd\"", Text(bundle));
        Assert.Contains("snap.wsdl.ref.types-2.xsd", Encoding.UTF8.GetString(bundle.References["snap.wsdl.ref.types.xsd"]));
        Assert.Contains("snap.wsdl.ref.types.xsd", Encoding.UTF8.GetString(bundle.References["snap.wsdl.ref.types-2.xsd"]));
    }

    [Fact]
    public async Task Wsdl_SingleFile_IsKeptByteForByte()
    {
        const string text = "<?xml version='1.0'?>\r\n<definitions xmlns='http://schemas.xmlsoap.org/wsdl/' />\r\n";
        Save("calc.wsdl", text);

        Assert.Equal(text, Text(await Bundle("calc.wsdl")));
    }

    [Fact]
    public async Task Wsdl_WithDtd_IsRejected()
    {
        Save("calc.wsdl", "<!DOCTYPE d [<!ENTITY x SYSTEM 'file:///etc/passwd'>]><d>&x;</d>");

        await Assert.ThrowsAsync<SourceFetchException>(() => Bundle("calc.wsdl"));
    }

    [Fact]
    public async Task Http_LoadsSameSiteOnly_WithCredentials()
    {
        var handler = new RoutingHandler(new()
        {
            ["https://api.example.com/svc?wsdl"] = "<definitions xmlns=\"http://schemas.xmlsoap.org/wsdl/\">" +
                "<import location=\"http://api.example.com/svc?wsdl=1\"/><import location=\"https://evil.example/x.wsdl\"/></definitions>",
            ["https://api.example.com/svc?wsdl=1"] = "<definitions xmlns=\"http://schemas.xmlsoap.org/wsdl/\"/>",
        });
        var source = new HttpOpenApiSource(
            new HttpClient(handler),
            "https://api.example.com/svc?wsdl",
            new SourceAuthDefinition { Type = "bearer", TokenVariable = "TOKEN" },
            new DictionarySecretResolver(new() { ["TOKEN"] = "secret" }));

        var bundle = await SpecBundler.BundleAsync(source, await source.FetchAsync(), "s.wsdl");

        Assert.Equal(["s.wsdl.ref.svc_wsdl_1.wsdl"], bundle.References.Keys);
        Assert.Contains("evil.example", Assert.Single(bundle.Warnings));
        Assert.Equal(2, handler.Requests.Count);
        Assert.All(handler.Requests, r => Assert.Equal(("https", "Bearer secret"), r));
    }

    private sealed class RoutingHandler(Dictionary<string, string> responses) : HttpMessageHandler
    {
        public List<(string Scheme, string? Authorization)> Requests { get; } = [];

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add((request.RequestUri!.Scheme, request.Headers.Authorization?.ToString()));
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                RequestMessage = request,
                Content = new StringContent(responses[request.RequestUri.AbsoluteUri]),
            });
        }
    }
}
