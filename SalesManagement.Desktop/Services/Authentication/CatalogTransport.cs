using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using SalesManagement.Desktop.Services.ApiClient;

namespace SalesManagement.Desktop.Services.Authentication;

public sealed partial class AuthenticationClient
{
    internal async Task<T?> SendCatalogAsync<T>(Uri endpoint, string token, HttpMethod method,
        string path, object? body, CancellationToken cancellationToken) where T : class
    {
        using var request = new HttpRequestMessage(method, GetUri(endpoint, "api/v1/" + path))
        {
            Headers = { Authorization = new AuthenticationHeaderValue("Bearer", token) }
        };
        if (body is not null)
        {
            request.Content = JsonContent.Create(body);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(_http.Timeout);
        using var response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        await response.Content.LoadIntoBufferAsync(16 * 1024 * 1024, timeout.Token);
        if (response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity
            or HttpStatusCode.BadRequest)
        {
            throw await CatalogProblemException.ReadAsync(response, timeout.Token);
        }

        response.EnsureSuccessStatusCode();
        return response.StatusCode == HttpStatusCode.NoContent
            ? null
            : await response.Content.ReadFromJsonAsync<T>(timeout.Token)
                ?? throw new InvalidDataException("Invalid catalog response.");
    }
}

public sealed partial class SessionManager
{
    internal async Task<T?> SendCatalogAsync<T>(HttpMethod method, string path, object? body,
        CancellationToken cancellationToken) where T : class
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var token = await GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return await client.SendCatalogAsync<T>(Endpoint, token, method, path, body, cancellationToken)
                    .ConfigureAwait(false);
            }
            catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.Unauthorized
                && method == HttpMethod.Get)
            {
                token = await GetAccessTokenAsync(cancellationToken, forceRefresh: true).ConfigureAwait(false);
                return await client.SendCatalogAsync<T>(Endpoint, token, method, path, body, cancellationToken)
                    .ConfigureAwait(false);
            }
        }
        catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.Unauthorized)
        {
            _tokens = null;
            throw new SessionExpiredException();
        }
        finally
        {
            _gate.Release();
        }
    }
}
