using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using SalesManagement.Contracts.Authentication;

namespace SalesManagement.Desktop.Services.Authentication;

internal sealed class AuthenticationClient : IDisposable
{
    private const string AuthPath = "api/v1/auth/";
    private readonly HttpClient _http = new(new HttpClientHandler
    {
        AllowAutoRedirect = false,
        UseCookies = false
    })
    {
        Timeout = TimeSpan.FromSeconds(8)
    };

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

    public async Task<HttpStatusCode> CheckReadinessAsync(Uri endpoint)
    {
        using var response = await _http.GetAsync(new Uri(endpoint, "health/ready"), HttpCompletionOption.ResponseHeadersRead);
        return response.StatusCode;
    }

    public Task<SessionResponse?> LoginAsync(Uri endpoint, LoginRequest login) =>
        ReadSessionAsync(endpoint, "login", login);

    public Task<SessionResponse?> RefreshAsync(Uri endpoint, string refreshToken) =>
        ReadSessionAsync(endpoint, "refresh", new RefreshRequest(refreshToken));

    public Task<HttpStatusCode> SignOutAsync(Uri endpoint, string token) =>
        SendAuthenticatedAsync(endpoint, "logout", token, null);

    public Task<HttpStatusCode> ChangePasswordAsync(Uri endpoint, string token, ChangePasswordRequest change) =>
        SendAuthenticatedAsync(endpoint, "change-password", token, JsonContent.Create(change));

    private async Task<SessionResponse?> ReadSessionAsync<T>(Uri endpoint, string action, T payload)
    {
        using var response = await _http.PostAsJsonAsync(new Uri(endpoint, AuthPath + action), payload);
        if (response.StatusCode == HttpStatusCode.Unauthorized)
        {
            return null;
        }

        response.EnsureSuccessStatusCode();
        var session = await response.Content.ReadFromJsonAsync<SessionResponse>();
        if (session is null || string.IsNullOrWhiteSpace(session.AccessToken)
            || string.IsNullOrWhiteSpace(session.RefreshToken))
        {
            throw new InvalidDataException("Invalid session response.");
        }

        return session;
    }

    private async Task<HttpStatusCode> SendAuthenticatedAsync(Uri endpoint, string action, string token, HttpContent? content)
    {
        using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(endpoint, AuthPath + action));
        request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", token);
        request.Content = content;
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead);
        return response.StatusCode;
    }

    public void Dispose() => _http.Dispose();
}
