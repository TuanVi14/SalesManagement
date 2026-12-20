using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Security.Authentication;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using SalesManagement.Contracts.Authentication;
using SalesManagement.Desktop.Services.ApiClient;
using SalesManagement.Desktop.Services.Authentication;
using static SalesManagement.Tests.Desktop.DesktopSessionTests;

namespace SalesManagement.Tests.Desktop;

public sealed class DesktopConnectionTests
{
    [Fact]
    public async Task HealthDistinguishesUnavailableApiFromDatabaseAndRecoversWithoutCredentials()
    {
        var replies = new Queue<(string Path, HttpStatusCode Code)>(
        [
            ("/health/live", HttpStatusCode.ServiceUnavailable),
            ("/health/live", HttpStatusCode.OK),
            ("/health/ready", HttpStatusCode.ServiceUnavailable),
            ("/health/live", HttpStatusCode.OK),
            ("/health/ready", HttpStatusCode.OK)
        ]);
        using var api = new AuthenticationClient(new TestHandler((request, _) =>
        {
            var reply = replies.Dequeue();
            Assert.Equal(HttpMethod.Get, request.Method);
            Assert.Null(request.Headers.Authorization);
            Assert.Equal(reply.Path, request.RequestUri!.AbsolutePath);
            return Task.FromResult(new HttpResponseMessage(reply.Code));
        }));
        Assert.Equal(HealthState.Unreachable, await api.CheckHealthAsync(Endpoint));
        Assert.Equal(HealthState.NotReady, await api.CheckHealthAsync(Endpoint));
        Assert.Equal(HealthState.Ready, await api.CheckHealthAsync(Endpoint));
        Assert.Empty(replies);
    }

    [Fact]
    public async Task HealthRequestTimesOutWithVietnameseFeedback()
    {
        using var api = new AuthenticationClient(new TestHandler(async (_, cancellationToken) =>
        {
            await Task.Delay(Timeout.InfiniteTimeSpan, cancellationToken);
            return new HttpResponseMessage(HttpStatusCode.OK);
        }), TimeSpan.FromMilliseconds(150));
        var timedOut = await Assert.ThrowsAnyAsync<OperationCanceledException>(() => api.CheckHealthAsync(Endpoint));
        Assert.Contains("phản hồi quá chậm", ApiFailure.GetMessage(timedOut), StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "xác thực")]
    [InlineData(HttpStatusCode.Forbidden, "không được cấp quyền")]
    [InlineData(HttpStatusCode.TooManyRequests, "quá nhiều yêu cầu")]
    [InlineData(HttpStatusCode.InternalServerError, "gặp sự cố")]
    public async Task LoginHttpErrorsHaveDistinctSafeFeedback(HttpStatusCode code, string messageFragment)
    {
        const string internalDetails = "internal-test-error-details";
        using var api = new AuthenticationClient(new TestHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(internalDetails) })));
        var failure = await Assert.ThrowsAsync<HttpRequestException>(() =>
            api.LoginAsync(Endpoint, new LoginRequest("fixture-user", "fixture-password")));
        Assert.Equal(code, failure.StatusCode);
        var message = ApiFailure.GetMessage(failure);
        Assert.Contains(messageFragment, message, StringComparison.Ordinal);
        Assert.DoesNotContain(internalDetails, message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task DefaultClientRejectsAnUntrustedTlsCertificate()
    {
        using var key = RSA.Create(2048);
        var certificateRequest = new CertificateRequest("CN=SalesManagement TLS QA", key,
            HashAlgorithmName.SHA256, RSASignaturePadding.Pkcs1);
        var names = new SubjectAlternativeNameBuilder();
        names.AddIpAddress(IPAddress.Loopback);
        certificateRequest.CertificateExtensions.Add(names.Build());
        using var certificate = certificateRequest.CreateSelfSigned(DateTimeOffset.UtcNow.AddMinutes(-1),
            DateTimeOffset.UtcNow.AddMinutes(15));
        using var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        var origin = new Uri($"https://127.0.0.1:{((IPEndPoint)listener.LocalEndpoint).Port}");
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(10));
        var server = AcceptTlsAsync(listener, certificate, deadline.Token);
        using var api = new AuthenticationClient();
        try
        {
            var failure = await Assert.ThrowsAsync<HttpRequestException>(() =>
                api.CheckHealthAsync(origin, deadline.Token));
            Assert.Equal(HttpRequestError.SecureConnectionError, failure.HttpRequestError);
            Assert.Contains("chứng chỉ HTTPS", ApiFailure.GetMessage(failure), StringComparison.Ordinal);
        }
        finally
        {
            await deadline.CancelAsync();
            await server;
        }
    }

    private static async Task AcceptTlsAsync(TcpListener listener, X509Certificate2 certificate,
        CancellationToken cancellationToken)
    {
        try
        {
            using var socket = await listener.AcceptTcpClientAsync(cancellationToken);
            using var tls = new SslStream(socket.GetStream());
            await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions { ServerCertificate = certificate },
                cancellationToken);
            var request = await tls.ReadAsync(new byte[1], cancellationToken);
            Assert.Equal(0, request);
        }
        catch (AuthenticationException)
        {
            // The peer can terminate the handshake after rejecting the certificate.
        }
        catch (IOException)
        {
            // Some clients close the socket without sending a TLS alert.
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
        }
    }
}
