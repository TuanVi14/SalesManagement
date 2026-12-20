using System.Net;
using System.Net.Http.Json;
using System.Text;
using SalesManagement.Contracts.Authentication;
using SalesManagement.Desktop.Services.ApiClient;
using SalesManagement.Desktop.Services.Authentication;

namespace SalesManagement.Tests.Desktop;

public sealed class DesktopSessionTests
{
    internal static readonly Uri Endpoint = new("https://sales-qa.example:7443");
    private static readonly DateTimeOffset Now = new(2026, 12, 20, 10, 0, 0, TimeSpan.Zero);
    internal static readonly SessionProfileResponse Profile = new("QA", "Nhân viên thử nghiệm",
        "Cửa hàng thử nghiệm", ["Cashier"],
        ["CatalogRead", "SalePost", "SaleReturnPost", "CashReceiptPost", "InventoryRead"]);

    [Fact]
    public async Task ConcurrentProfileRequestsUseOneRotationAndTheNewAccessToken()
    {
        var refreshStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseRefresh = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var refreshCount = 0;
        var profileCount = 0;
        using var api = new AuthenticationClient(new TestHandler(async (request, cancellationToken) =>
        {
            if (request.RequestUri!.AbsolutePath.EndsWith("/refresh", StringComparison.Ordinal))
            {
                Assert.Equal(HttpMethod.Post, request.Method);
                Interlocked.Increment(ref refreshCount);
                refreshStarted.TrySetResult();
                await releaseRefresh.Task.WaitAsync(cancellationToken);
                return Json(Tokens("rotated-access", Now.AddMinutes(15)));
            }

            Assert.Equal("/api/v1/auth/me", request.RequestUri.AbsolutePath);
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Equal("rotated-access", request.Headers.Authorization?.Parameter);
            Interlocked.Increment(ref profileCount);
            return Json(Profile);
        }));
        var session = new SessionManager(api, Endpoint, Tokens("expired-access", Now.AddSeconds(-1)),
            new FixedClock());

        var first = session.GetProfileAsync();
        await refreshStarted.Task.WaitAsync(TimeSpan.FromSeconds(5));
        var parallel = new[] { first, session.GetProfileAsync(), session.GetProfileAsync() };
        releaseRefresh.SetResult();
        Assert.All(await Task.WhenAll(parallel), profile => Assert.Equal(Profile.Username, profile.Username));
        Assert.Equal(1, refreshCount);
        Assert.Equal(3, profileCount);
    }

    [Fact]
    public async Task ExpiredRefreshTokenIsDiscardedWithoutRequest()
    {
        using var api = new AuthenticationClient(new TestHandler((_, _) =>
            throw new InvalidOperationException("Expiry should be determined locally.")));
        var session = new SessionManager(api, Endpoint,
            Tokens("expired-access", Now.AddMinutes(-10)) with { RefreshTokenExpiresAtUtc = Now.AddMinutes(-1) },
            new FixedClock());
        await Assert.ThrowsAsync<SessionExpiredException>(() => session.GetProfileAsync());
        await session.SignOutAsync();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task UnauthorizedProfileOrRefreshEndsLocalSession(bool accessExpired)
    {
        var attempts = 0;
        using var api = new AuthenticationClient(new TestHandler((request, _) =>
        {
            Assert.Equal(accessExpired || attempts > 0 ? "/api/v1/auth/refresh" : "/api/v1/auth/me",
                request.RequestUri!.AbsolutePath);
            attempts++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
        }));
        var session = new SessionManager(api, Endpoint, Tokens("test-access", Now.AddMinutes(accessExpired ? -1 : 5)),
            new FixedClock());
        await Assert.ThrowsAsync<SessionExpiredException>(() => session.GetProfileAsync());
        await Assert.ThrowsAsync<SessionExpiredException>(() => session.GetProfileAsync());
        Assert.Equal(accessExpired ? 1 : 2, attempts);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task LogoutClearsLocalSessionWhenTheServerDoesNotConfirm(bool unauthorized)
    {
        var attempts = 0;
        using var api = new AuthenticationClient(new TestHandler((request, _) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("/api/v1/auth/logout", request.RequestUri!.AbsolutePath);
            Assert.Equal("test-access", request.Headers.Authorization?.Parameter);
            attempts++;
            if (unauthorized)
            {
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.Unauthorized));
            }

            throw new HttpRequestException(HttpRequestError.ConnectionError);
        }));
        var session = new SessionManager(api, Endpoint, Tokens("test-access", Now.AddMinutes(5)), new FixedClock());
        var failure = await Assert.ThrowsAsync<HttpRequestException>(() => session.SignOutAsync());
        Assert.Equal(unauthorized ? HttpStatusCode.Unauthorized : null, failure.StatusCode);
        await Assert.ThrowsAsync<SessionExpiredException>(() => session.GetProfileAsync());
        await session.SignOutAsync();
        Assert.Equal(1, attempts);
    }

    [Fact]
    public async Task WrongCurrentPasswordRetainsSessionThenSuccessfulChangeClosesIt()
    {
        var attempts = 0;
        using var api = new AuthenticationClient(new TestHandler((request, _) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("/api/v1/auth/change-password", request.RequestUri!.AbsolutePath);
            Assert.Equal("test-access", request.Headers.Authorization?.Parameter);
            var result = ++attempts == 1
                ? new HttpResponseMessage(HttpStatusCode.Unauthorized)
                {
                    Content = new StringContent("""{"code":"invalid_current_password"}""", Encoding.UTF8,
                        "application/problem+json")
                }
                : new HttpResponseMessage(HttpStatusCode.NoContent);
            return Task.FromResult(result);
        }));
        var session = new SessionManager(api, Endpoint, Tokens("test-access", Now.AddMinutes(5)), new FixedClock());
        var change = new ChangePasswordRequest("fixture-current", "fixture-replacement");
        await Assert.ThrowsAsync<InvalidCurrentPasswordException>(() => session.ChangePasswordAsync(change));
        Assert.Equal(1, attempts);
        await session.ChangePasswordAsync(change);
        await Assert.ThrowsAsync<SessionExpiredException>(() => session.GetProfileAsync());
        Assert.Equal(2, attempts);
    }

    [Fact]
    public async Task LossOfRefreshResponseDoesNotReplayTheWrite()
    {
        var attempts = 0;
        using var api = new AuthenticationClient(new TestHandler((request, _) =>
        {
            Assert.Equal("/api/v1/auth/refresh", request.RequestUri!.AbsolutePath);
            attempts++;
            throw new HttpRequestException(HttpRequestError.ConnectionError);
        }));
        var session = new SessionManager(api, Endpoint, Tokens("test-access", Now.AddMinutes(-1)), new FixedClock());
        var failure = await Assert.ThrowsAnyAsync<SessionExpiredException>(() => session.GetProfileAsync());
        Assert.Contains("Không thể xác nhận làm mới phiên", ApiFailure.GetMessage(failure), StringComparison.Ordinal);
        await Assert.ThrowsAsync<SessionExpiredException>(() => session.GetProfileAsync());
        Assert.Equal(1, attempts);
    }

    [Fact]
    public async Task UnconfirmedPasswordChangeClosesSessionWithoutRepeatingThePost()
    {
        var attempts = 0;
        using var api = new AuthenticationClient(new TestHandler((request, _) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Equal("/api/v1/auth/change-password", request.RequestUri!.AbsolutePath);
            attempts++;
            return Task.FromResult(new HttpResponseMessage(HttpStatusCode.InternalServerError));
        }));
        var session = new SessionManager(api, Endpoint, Tokens("test-access", Now.AddMinutes(5)), new FixedClock());
        var failure = await Assert.ThrowsAnyAsync<SessionExpiredException>(() =>
            session.ChangePasswordAsync(new ChangePasswordRequest("fixture-current", "fixture-replacement")));
        Assert.Contains("Chưa xác định kết quả đổi mật khẩu", ApiFailure.GetMessage(failure), StringComparison.Ordinal);
        await Assert.ThrowsAsync<SessionExpiredException>(() => session.GetProfileAsync());
        Assert.Equal(1, attempts);
    }

    internal static SessionResponse FreshTokens() => new("test-access", "test-refresh", DateTimeOffset.UtcNow.AddMinutes(10),
        DateTimeOffset.UtcNow.AddHours(1), false);

    private static SessionResponse Tokens(string accessToken, DateTimeOffset accessExpiry) =>
        new(accessToken, "test-refresh", accessExpiry, Now.AddHours(8), false);

    internal static HttpResponseMessage Json<T>(T value) => new(HttpStatusCode.OK) { Content = JsonContent.Create(value) };

    internal sealed class TestHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            send(request, cancellationToken);
    }

    private sealed class FixedClock : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => Now;
    }
}
