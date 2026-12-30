using System.Net;
using System.Net.Http.Headers;
using System.Text;
using SpecWatch.Core.Configuration;

namespace SpecWatch.Core.Sources;

/// <summary>
/// Fetches an OpenAPI document over HTTP/HTTPS, applying configured source
/// authentication (see AGENTS.md, Sections 4.1 and 7.4). Secret values are
/// resolved from environment variables and never logged.
/// </summary>
public sealed class HttpOpenApiSource : IOpenApiSource
{
    private readonly HttpClient _httpClient;
    private readonly string _url;
    private readonly SourceAuthDefinition? _auth;
    private readonly ISecretResolver _secretResolver;

    /// <summary>Where the spec was found after redirects.</summary>
    private Uri? _documentLocation;

    public HttpOpenApiSource(
        HttpClient httpClient,
        string url,
        SourceAuthDefinition? auth,
        ISecretResolver secretResolver)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        ArgumentException.ThrowIfNullOrWhiteSpace(url);
        ArgumentNullException.ThrowIfNull(secretResolver);

        _httpClient = httpClient;
        _url = url;
        _auth = auth;
        _secretResolver = secretResolver;
    }

    public string Description => $"url:{_url}";

    public async Task<OpenApiFetchResult> FetchAsync(CancellationToken cancellationToken = default)
    {
        var requested = new Uri(_url);
        var (content, location) = await GetAsync(requested, cancellationToken).ConfigureAwait(false);
        _documentLocation = location;

        return new OpenApiFetchResult
        {
            Content = content,
            Location = location,
            SourceDescription = Description,
        };
    }

    /// <summary>Loads documents from the spec's own scheme, host and port only.</summary>
    public async Task<byte[]?> FetchReferenceAsync(Uri location, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(location);

        var requested = new Uri(_url);

        // Services behind a TLS proxy often advertise themselves as plain http.
        if (requested.Scheme == Uri.UriSchemeHttps && requested.IsDefaultPort &&
            location.Scheme == Uri.UriSchemeHttp && location.IsDefaultPort)
        {
            location = new UriBuilder(location) { Scheme = Uri.UriSchemeHttps, Port = -1 }.Uri;
        }

        if (!SameOrigin(location, requested) && !SameOrigin(location, _documentLocation ?? requested))
        {
            return null;
        }

        return (await GetAsync(location, cancellationToken).ConfigureAwait(false)).Content;
    }

    private static bool SameOrigin(Uri a, Uri b) =>
        Uri.Compare(a, b, UriComponents.SchemeAndServer, UriFormat.Unescaped, StringComparison.OrdinalIgnoreCase) == 0;

    private async Task<(byte[] Content, Uri Location)> GetAsync(Uri location, CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(HttpMethod.Get, location);

        // Credentials belong to the configured site, not to one it redirected to.
        if (SameOrigin(location, new Uri(_url)))
        {
            ApplyAuth(request);
        }

        try
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                throw new SourceFetchException(
                    $"Failed to fetch OpenAPI spec from '{location}': HTTP {(int)response.StatusCode} {response.ReasonPhrase}.");
            }

            var content = await response.Content.ReadAsByteArrayAsync(cancellationToken).ConfigureAwait(false);
            return (content, response.RequestMessage?.RequestUri ?? location);
        }
        catch (HttpRequestException ex)
        {
            throw new SourceFetchException($"Failed to fetch OpenAPI spec from '{location}': {ex.Message}", ex);
        }
        catch (TaskCanceledException ex) when (!cancellationToken.IsCancellationRequested)
        {
            throw new SourceFetchException($"Timed out fetching OpenAPI spec from '{location}'.", ex);
        }
    }

    private void ApplyAuth(HttpRequestMessage request)
    {
        var type = _auth?.Type;
        if (string.IsNullOrWhiteSpace(type) ||
            type.Equals("anonymous", StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        switch (type.ToLowerInvariant())
        {
            case "bearer":
            {
                var token = RequireSecret(_auth!.TokenVariable, "source.auth.tokenVariable");
                request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
                break;
            }

            case "header":
            {
                var value = RequireSecret(_auth!.ValueVariable, "source.auth.valueVariable");
                request.Headers.TryAddWithoutValidation(_auth.Name!, value);
                break;
            }

            case "basic":
            {
                var username = RequireSecret(_auth!.UsernameVariable, "source.auth.usernameVariable");
                var password = RequireSecret(_auth.PasswordVariable, "source.auth.passwordVariable");
                var encoded = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{username}:{password}"));
                request.Headers.Authorization = new AuthenticationHeaderValue("Basic", encoded);
                break;
            }

            default:
                throw new SourceFetchException($"Unsupported source auth type '{type}' for '{_url}'.");
        }
    }

    private string RequireSecret(string? variableName, string field)
    {
        if (string.IsNullOrWhiteSpace(variableName))
        {
            throw new SourceFetchException($"Missing '{field}' for authenticated source '{_url}'.");
        }

        var secret = _secretResolver.GetSecret(variableName);
        if (string.IsNullOrEmpty(secret))
        {
            // Report only the variable name, never the value.
            throw new SourceFetchException(
                $"Environment variable '{variableName}' (referenced by '{field}') is not set for source '{_url}'.");
        }

        return secret;
    }
}
