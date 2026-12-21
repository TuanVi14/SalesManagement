using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using SalesManagement.Contracts.Authentication;
using SalesManagement.Desktop.Services.ApiClient;

namespace SalesManagement.Desktop.Services.Authentication;

public enum HealthState
{
    Ready,
    NotReady,
    Unreachable
}

public sealed partial class AuthenticationClient : IDisposable
{
    private const string AuthPath = "api/v1/auth/";
    private readonly HttpClient _http;
    private readonly HttpClient _batchHttp;

    public AuthenticationClient() : this(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    })
    {
    }

    public AuthenticationClient(HttpMessageHandler handler, TimeSpan? timeout = null)
    {
        _http = new HttpClient(handler)
        {
            Timeout = timeout ?? TimeSpan.FromSeconds(8),
            MaxResponseContentBufferSize = 128 * 1024
        };
        _batchHttp = new HttpClient(handler, disposeHandler: false)
        {
            Timeout = timeout ?? TimeSpan.FromMinutes(2)
        };
    }

    public static bool TryParseEndpoint(string value, out Uri? endpoint)
    {
        endpoint = null;
        if (!Uri.TryCreate(value.Trim(), UriKind.Absolute, out var uri)
            || uri.Scheme != Uri.UriSchemeHttps || string.IsNullOrEmpty(uri.Host)
            || uri.UserInfo.Length != 0 || uri.Query.Length != 0 || uri.Fragment.Length != 0
            || uri.AbsolutePath != "/")
        {
            return false;
        }

        endpoint = uri;
        return true;
    }

    public async Task<HealthState> CheckHealthAsync(Uri endpoint, CancellationToken cancellationToken = default)
    {
        var live = await GetHealthStatusAsync(endpoint, "health/live", cancellationToken);
        if (live != HttpStatusCode.OK)
        {
            return HealthState.Unreachable;
        }

        var ready = await GetHealthStatusAsync(endpoint, "health/ready", cancellationToken);
        return ready == HttpStatusCode.OK ? HealthState.Ready : HealthState.NotReady;
    }

    public Task<SessionResponse> LoginAsync(Uri endpoint, LoginRequest login, CancellationToken cancellationToken = default) =>
        ReadSessionAsync(endpoint, "login", login, cancellationToken);

    internal Task<SessionResponse> RefreshAsync(Uri endpoint, string refreshToken, CancellationToken cancellationToken) =>
        ReadSessionAsync(endpoint, "refresh", new RefreshRequest(refreshToken), cancellationToken);

    internal async Task<SessionProfileResponse> GetProfileAsync(Uri endpoint, string token, CancellationToken cancellationToken)
    {
        using var request = CreateAuthenticatedRequest(endpoint, HttpMethod.Get, "me", token);
        using var response = await _http.SendAsync(request, cancellationToken);
        response.EnsureSuccessStatusCode();
        var profile = await response.Content.ReadFromJsonAsync<SessionProfileResponse>(cancellationToken);
        if (profile is null || string.IsNullOrWhiteSpace(profile.Username) || string.IsNullOrWhiteSpace(profile.StoreName)
            || profile.RoleCodes is null || profile.PermissionCodes is null)
        {
            throw new InvalidDataException("Invalid profile response.");
        }

        return profile;
    }

    internal async Task SignOutAsync(Uri endpoint, string token, CancellationToken cancellationToken)
    {
        using var request = CreateAuthenticatedRequest(endpoint, HttpMethod.Post, "logout", token);
        using var response = await _http.SendAsync(request, cancellationToken);
        EnsureNoContent(response);
    }

    internal async Task ChangePasswordAsync(Uri endpoint, string token, ChangePasswordRequest change,
        CancellationToken cancellationToken)
    {
        using var request = CreateAuthenticatedRequest(endpoint, HttpMethod.Post, "change-password", token);
        request.Content = JsonContent.Create(change);
        using var response = await _http.SendAsync(request, cancellationToken);
        if (response.StatusCode == HttpStatusCode.Unauthorized
            && response.Content.Headers.ContentType?.MediaType == "application/problem+json")
        {
            try
            {
                using var problem = await response.Content.ReadFromJsonAsync<JsonDocument>(cancellationToken);
                if (problem?.RootElement is { ValueKind: JsonValueKind.Object } root
                    && root.TryGetProperty("code", out var code)
                    && code.ValueKind == JsonValueKind.String && code.GetString() == "invalid_current_password")
                {
                    throw new InvalidCurrentPasswordException();
                }
            }
            catch (JsonException)
            {
                // A malformed error body does not turn an unauthorized response into a credential error.
            }
        }

        EnsureNoContent(response);
    }

    private async Task<HttpStatusCode> GetHealthStatusAsync(Uri endpoint, string path, CancellationToken cancellationToken)
    {
        using var response = await _http.GetAsync(GetUri(endpoint, path), HttpCompletionOption.ResponseHeadersRead,
            cancellationToken);
        return response.StatusCode;
    }

    private async Task<SessionResponse> ReadSessionAsync<T>(Uri endpoint, string action, T payload,
        CancellationToken cancellationToken)
    {
        using var response = await _http.PostAsJsonAsync(GetUri(endpoint, AuthPath + action), payload, cancellationToken);
        response.EnsureSuccessStatusCode();
        var session = await response.Content.ReadFromJsonAsync<SessionResponse>(cancellationToken);
        if (session is null || string.IsNullOrWhiteSpace(session.AccessToken)
            || string.IsNullOrWhiteSpace(session.RefreshToken) || session.AccessTokenExpiresAtUtc == default
            || session.AccessTokenExpiresAtUtc > session.RefreshTokenExpiresAtUtc)
        {
            throw new InvalidDataException("Invalid session response.");
        }

        return session;
    }

    private static HttpRequestMessage CreateAuthenticatedRequest(Uri endpoint, HttpMethod method, string action, string token)
    {
        return new HttpRequestMessage(method, GetUri(endpoint, AuthPath + action))
        {
            Headers = { Authorization = new AuthenticationHeaderValue("Bearer", token) }
        };
    }

    private static Uri GetUri(Uri endpoint, string path)
    {
        if (!endpoint.IsAbsoluteUri || !TryParseEndpoint(endpoint.AbsoluteUri, out var trustedFormat))
        {
            throw new ArgumentException("An HTTPS origin is required.", nameof(endpoint));
        }

        return new Uri(trustedFormat!, path);
    }

    private static void EnsureNoContent(HttpResponseMessage response)
    {
        response.EnsureSuccessStatusCode();
        if (response.StatusCode != HttpStatusCode.NoContent)
        {
            throw new InvalidDataException("Unexpected action response.");
        }
    }

    public void Dispose()
    {
        _batchHttp.Dispose();
        _http.Dispose();
    }
}
