using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using SalesManagement.Desktop.Services.ApiClient;

namespace SalesManagement.Desktop.Services.Authentication;

public sealed partial class AuthenticationClient
{
    internal async Task<T?> SendCatalogAsync<T>(Uri endpoint, string token, HttpMethod method,
        string path, object? body, CancellationToken cancellationToken,
        Guid? idempotencyKey = null, TimeSpan? timeoutOverride = null) where T : class
    {
        using var request = new HttpRequestMessage(method, GetUri(endpoint, "api/v1/" + path))
        {
            Headers = { Authorization = new AuthenticationHeaderValue("Bearer", token) }
        };
        if (body is not null)
        {
            request.Content = body as HttpContent ?? JsonContent.Create(body);
        }
        if (idempotencyKey is { } key) request.Headers.Add("Idempotency-Key", key.ToString("D"));

        var transport = timeoutOverride.HasValue ? _batchHttp : _http;
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(timeoutOverride ?? transport.Timeout);
        using var response = await transport.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, timeout.Token);
        var maxResponseBytes = timeoutOverride.HasValue ? 128 * 1024 * 1024 : 16 * 1024 * 1024;
        await response.Content.LoadIntoBufferAsync(maxResponseBytes, timeout.Token);
        if (response.StatusCode is HttpStatusCode.Conflict or HttpStatusCode.UnprocessableEntity
            or HttpStatusCode.BadRequest ||
            (response.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound &&
                response.Content.Headers.ContentType?.MediaType == "application/problem+json"))
        {
            throw await CatalogProblemException.ReadAsync(response, timeout.Token);
        }

        response.EnsureSuccessStatusCode();
        if (typeof(T) == typeof(byte[])) return (T)(object)await response.Content.ReadAsByteArrayAsync(timeout.Token);
        return response.StatusCode == HttpStatusCode.NoContent
            ? null
            : await response.Content.ReadFromJsonAsync<T>(timeout.Token)
                ?? throw new InvalidDataException("Invalid catalog response.");
    }
}

public sealed partial class SessionManager
{
    internal async Task<T?> SendCatalogAsync<T>(HttpMethod method, string path, object? body,
        CancellationToken cancellationToken, Guid? idempotencyKey = null, TimeSpan? timeoutOverride = null) where T : class
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var token = await GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return await client.SendCatalogAsync<T>(Endpoint, token, method, path, body, cancellationToken,
                        idempotencyKey, timeoutOverride)
                    .ConfigureAwait(false);
            }
            catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.Unauthorized
                && method == HttpMethod.Get)
            {
                token = await GetAccessTokenAsync(cancellationToken, forceRefresh: true).ConfigureAwait(false);
                return await client.SendCatalogAsync<T>(Endpoint, token, method, path, body, cancellationToken,
                        idempotencyKey, timeoutOverride)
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
