using System.Net;
using SalesManagement.Contracts.Authentication;
using SalesManagement.Desktop.Services.ApiClient;

namespace SalesManagement.Desktop.Services.Authentication;

public sealed partial class SessionManager(AuthenticationClient client, Uri endpoint, SessionResponse tokens, TimeProvider? clock = null)
{
    private static readonly TimeSpan RefreshAhead = TimeSpan.FromSeconds(30);
    private readonly SemaphoreSlim _gate = new(1, 1);
    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private SessionResponse? _tokens = tokens;

    public Uri Endpoint { get; } = endpoint;
    public DateTimeOffset ExpiresAtUtc { get; } = tokens.RefreshTokenExpiresAtUtc;

    public async Task<SessionProfileResponse> GetProfileAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var token = await GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                return await client.GetProfileAsync(Endpoint, token, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.Unauthorized)
            {
                // Only a read is repeated. The server may have expired the bearer before the client clocks it.
                token = await GetAccessTokenAsync(cancellationToken, forceRefresh: true).ConfigureAwait(false);
                return await client.GetProfileAsync(Endpoint, token, cancellationToken).ConfigureAwait(false);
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

    public async Task ChangePasswordAsync(ChangePasswordRequest request, CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            var token = await GetAccessTokenAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                await client.ChangePasswordAsync(Endpoint, token, request, cancellationToken).ConfigureAwait(false);
                _tokens = null;
            }
            catch (Exception exception) when (exception is OperationCanceledException or InvalidDataException
                or HttpRequestException { StatusCode: null or >= HttpStatusCode.InternalServerError })
            {
                _tokens = null;
                if (exception is OperationCanceledException && cancellationToken.IsCancellationRequested)
                {
                    throw;
                }

                throw new UnconfirmedPasswordChangeException(exception);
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

    public async Task SignOutAsync(CancellationToken cancellationToken = default)
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            if (_tokens is not null)
            {
                var accessToken = await GetAccessTokenAsync(cancellationToken, refreshAhead: false).ConfigureAwait(false);
                await client.SignOutAsync(Endpoint, accessToken, cancellationToken).ConfigureAwait(false);
            }
        }
        catch (SessionExpiredException exception) when (exception is not UnconfirmedRefreshException)
        {
            // The session has elapsed or the server no longer recognizes its refresh token.
        }
        finally
        {
            _tokens = null;
            _gate.Release();
        }
    }

    internal async Task ClearLocalAsync()
    {
        await _gate.WaitAsync().ConfigureAwait(false);
        try
        {
            _tokens = null;
        }
        finally
        {
            _gate.Release();
        }
    }

    private async Task<string> GetAccessTokenAsync(CancellationToken cancellationToken,
        bool refreshAhead = true, bool forceRefresh = false)
    {
        var now = _clock.GetUtcNow();
        if (_tokens is null || _tokens.RefreshTokenExpiresAtUtc <= now)
        {
            _tokens = null;
            throw new SessionExpiredException();
        }

        if (forceRefresh || _tokens.AccessTokenExpiresAtUtc <= now
            || (refreshAhead && _tokens.AccessTokenExpiresAtUtc <= now.Add(RefreshAhead)
                && _tokens.AccessTokenExpiresAtUtc.AddSeconds(1) < _tokens.RefreshTokenExpiresAtUtc))
        {
            var current = _tokens;
            _tokens = null;
            try
            {
                _tokens = await client.RefreshAsync(Endpoint, current.RefreshToken, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.TooManyRequests)
            {
                // Responses emitted before the refresh action allow a later attempt.
                _tokens = current;
                throw;
            }
            catch (HttpRequestException exception) when (exception.StatusCode == HttpStatusCode.Unauthorized)
            {
                throw new SessionExpiredException();
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                throw;
            }
            catch (Exception exception) when (ApiFailure.IsExpected(exception))
            {
                // The old secret may already be rotated if the response was lost. Never replay an uncertain refresh.
                throw new UnconfirmedRefreshException(exception);
            }
        }

        return _tokens.AccessToken;
    }
}
