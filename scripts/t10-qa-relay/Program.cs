using System.Diagnostics;
using System.Globalization;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Security.Cryptography.X509Certificates;
using System.Text;
using System.Text.Json;
using System.Text.RegularExpressions;

const int maxBodyLength = 1024 * 1024;
const string returns = "/api/v1/documents/returns/sale";
var arguments = ParseArguments(args);
var mode = arguments["--mode"];
if (mode is not ("get" or "post") || arguments.ContainsKey("--arm-file") != (mode == "get"))
    throw new ArgumentException("Choose get with an arm file, or post without an arm file.");

var manifestPath = Path.GetFullPath(arguments["--launch-manifest"]);
var fixtureDirectory = Path.GetDirectoryName(manifestPath)!;
var fixture = Path.GetFileName(fixtureDirectory);
var repo = Path.GetFullPath(Path.Combine(fixtureDirectory, "..", "..", ".."));
if (!Regex.IsMatch(fixture, @"\ASalesManagement_T04_T10_[0-9]{17}\z", RegexOptions.CultureInvariant) ||
    !SamePath(fixtureDirectory, Path.Combine(repo, "artifacts", "t10-desktop-qa", fixture)) ||
    !Regex.IsMatch(Path.GetFileName(manifestPath), @"\Alaunch-[0-9]{8}_[0-9]{6}_[0-9]{3}\.json\z", RegexOptions.CultureInvariant))
    throw new ArgumentException("Select a launch manifest from the T10 Desktop QA fixture folder.");

using var manifest = JsonDocument.Parse(File.ReadAllBytes(manifestPath));
var launch = manifest.RootElement;
if (launch.GetProperty("database").GetString() != fixture ||
    launch.GetProperty("tls").GetString() != "Windows default trust HTTPS and verified SQL TCP" ||
    !Uri.TryCreate(launch.GetProperty("apiUrl").GetString(), UriKind.Absolute, out var upstream) ||
    upstream.Scheme != "https" || upstream.Host != "localhost" || upstream.Port < 1024 ||
    upstream.AbsolutePath != "/" || upstream.UserInfo.Length != 0 || upstream.Query.Length != 0 || upstream.Fragment.Length != 0)
    throw new ArgumentException("The manifest must identify this fixture and its verified HTTPS localhost endpoint.");

var executable = Path.Combine(repo, "artifacts", "publish", "t10", "api", "SalesManagement.Api.exe");
using var api = Process.GetProcessById(launch.GetProperty("apiPid").GetInt32());
using (var executableStream = File.OpenRead(executable))
{
    if (api.HasExited || !SamePath(api.MainModule?.FileName, executable) ||
        !string.Equals(Convert.ToHexString(SHA256.HashData(executableStream)),
            launch.GetProperty("apiSha256").GetString(), StringComparison.OrdinalIgnoreCase))
        throw new InvalidOperationException("API process or binary SHA256 does not match the verified QA launch.");
}

var note = arguments["--draft-note"];
if (!long.TryParse(arguments["--draft-id"], NumberStyles.None, CultureInfo.InvariantCulture, out var id) || id <= 0 ||
    !long.TryParse(arguments["--original-id"], NumberStyles.None, CultureInfo.InvariantCulture, out var originalId) ||
    originalId <= 0 || id == originalId ||
    !int.TryParse(arguments["--listen-port"], NumberStyles.None, CultureInfo.InvariantCulture, out var port) ||
    port is < 1024 or > 65535 || port == upstream.Port ||
    !Regex.IsMatch(note, @"\AQA10-[A-Z0-9]{2,16}-[0-9]{14}\z", RegexOptions.CultureInvariant))
    throw new ArgumentException("Supply the exact synthetic draft, its original, and a separate local port.");

var caseFolder = mode == "get" ? "GetTimeoutRecovery" : "PostResponseLossAfterCommitAndReplay";
var stamp = fixture["SalesManagement_T04_T10_".Length..];
var expectedResults = Path.Combine(repo, "artifacts", "t10-desktop-e2e", stamp, caseFolder);
var evidencePath = Path.GetFullPath(arguments["--evidence"]);
var evidenceDirectory = Path.GetDirectoryName(evidencePath);
if ((!SamePath(evidenceDirectory, fixtureDirectory) && !SamePath(evidenceDirectory, expectedResults)) ||
    !evidencePath.EndsWith(".jsonl", StringComparison.OrdinalIgnoreCase))
    throw new ArgumentException("Relay evidence must be a new JSONL in the verified fixture or matching case folder.");
var armPath = mode == "get" ? Path.GetFullPath(arguments["--arm-file"]) : null;
if (armPath is not null && (!SamePath(Path.GetDirectoryName(armPath), evidenceDirectory!) ||
    SamePath(armPath, evidencePath) || File.Exists(armPath)))
    throw new ArgumentException("Start with a new arm marker path in the relay evidence folder.");

using var certificate = LoadTrustedCertificate();
using var evidence = new StreamWriter(new FileStream(evidencePath, FileMode.CreateNew, FileAccess.Write, FileShare.Read))
    { AutoFlush = true };
using var gate = new SemaphoreSlim(1, 1);
using var http = new HttpClient(new SocketsHttpHandler
{
    UseProxy = false,
    AllowAutoRedirect = false,
    UseCookies = false,
    ConnectCallback = async (request, cancellationToken) =>
    {
        if (request.DnsEndPoint.Host != "localhost" || request.DnsEndPoint.Port != upstream.Port || api.HasExited)
            throw new HttpRequestException("Verified local API unavailable.");
        var socket = new Socket(AddressFamily.InterNetwork, SocketType.Stream, ProtocolType.Tcp);
        try
        {
            await socket.ConnectAsync(IPAddress.Loopback, upstream.Port, cancellationToken);
            return new NetworkStream(socket, ownsSocket: true);
        }
        catch
        {
            socket.Dispose();
            throw;
        }
    }
}) { Timeout = TimeSpan.FromSeconds(20) };

var builder = WebApplication.CreateSlimBuilder(new WebApplicationOptions { Args = [], EnvironmentName = "Production" });
builder.Configuration.Sources.Clear();
builder.Configuration.AddInMemoryCollection();
builder.Logging.ClearProviders();
builder.WebHost.UseSetting(WebHostDefaults.PreventHostingStartupKey, "true");
builder.WebHost.ConfigureKestrel(settings =>
{
    settings.AddServerHeader = false;
    settings.Limits.MaxRequestBodySize = maxBodyLength;
    settings.Listen(IPAddress.Loopback, port, endpoint => endpoint.UseHttps(certificate));
});
var app = builder.Build();
var detail = FormattableString.Invariant($"{returns}/{id}");
var post = detail + "/post";
var preview = returns + "/preview";
var reads = new HashSet<string>(StringComparer.Ordinal)
{
    "/health/live", "/health/ready", "/api/v1/auth/me", "/api/v1/cash-accounts",
    returns, returns + "/originals", FormattableString.Invariant($"{returns}/originals/{originalId}"), detail
};
var authentication = new HashSet<string>(StringComparer.Ordinal)
    { "/api/v1/auth/login", "/api/v1/auth/refresh", "/api/v1/auth/logout" };
string? draftVersion = null;
string? fingerprint = null;
Replay? replay = null;
var targetPostAttempted = false;
var postedObserved = false;
var armConsumed = false;
var timeoutConfirmed = false;
var lookupRecovered = false;

app.Run(async context =>
{
    var request = context.Request;
    var path = request.Path.Value!;
    var isGet = HttpMethods.IsGet(request.Method);
    var isPost = HttpMethods.IsPost(request.Method);
    var isTargetGet = isGet && path == detail && !request.QueryString.HasValue;
    var isTargetPost = mode == "post" && isPost && path == post && !request.QueryString.HasValue;
    var isPreview = isPost && path == preview && !request.QueryString.HasValue;
    var allowedRead = isGet && reads.Contains(path) && (path != detail || isTargetGet);
    var allowedWrite = isPost && !request.QueryString.HasValue && (authentication.Contains(path) || isTargetPost || isPreview);
    if (api.HasExited || request.Host.Host != "localhost" || request.Host.Port != port || !(allowedRead || allowedWrite))
    {
        Record(isGet ? "relay-blocked-read-route" : "relay-blocked-write-route", 403, null);
        context.Response.StatusCode = StatusCodes.Status403Forbidden;
        return;
    }

    var target = isTargetGet || isTargetPost;
    var gateHeld = false;
    try
    {
        if (target)
        {
            await gate.WaitAsync(context.RequestAborted);
            gateHeld = true;
        }

        var auth = request.Headers.Authorization.ToString();
        var key = request.Headers["Idempotency-Key"].ToString();
        byte[]? body = null;
        if (isPost)
        {
            using var buffer = new MemoryStream();
            await request.Body.CopyToAsync(buffer, context.RequestAborted);
            body = buffer.ToArray();
        }
        if (isPreview)
        {
            using var submitted = JsonDocument.Parse(body!);
            if (!HasOriginal(submitted.RootElement, "originalDocumentId"))
            {
                Record("relay-blocked-preview-origin", 403, null);
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return;
            }
        }

        if (isTargetPost)
        {
            using var submitted = JsonDocument.Parse(body!);
            if (targetPostAttempted || draftVersion is null || !auth.StartsWith("Bearer ", StringComparison.Ordinal) ||
                !Guid.TryParseExact(key, "D", out var parsedKey) || parsedKey == Guid.Empty ||
                StringProperty(submitted.RootElement, "expectedVersion") != draftVersion)
            {
                Record("target-post-precondition-rejected", 409, null);
                context.Response.StatusCode = StatusCodes.Status409Conflict;
                return;
            }
            targetPostAttempted = true;
            fingerprint = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(key)));
            Record("target-post-sent", null, fingerprint);
        }

        var destination = new Uri(upstream, request.Path.ToUriComponent() + request.QueryString.ToUriComponent());
        var reply = await Send(destination, request.Method, auth, isTargetPost ? key : "", request.ContentType, body);
        if (isTargetPost)
        {
            var posted = reply.Status == 200 && MatchDocument(reply.Body, 1, out _);
            Record(posted ? "upstream-posted-response-dropped" : "upstream-post-not-dropped", reply.Status, fingerprint);
            if (posted)
            {
                replay = new Replay(auth, key, request.ContentType, body!, SHA256.HashData(reply.Body));
                context.Abort();
                return;
            }
        }

        var lookupPosted = isTargetGet && reply.Status == 200 && MatchDocument(reply.Body, 1, out _);
        if (isTargetGet && mode == "post" && !targetPostAttempted && reply.Status == 200 &&
            MatchDocument(reply.Body, 0, out var observedVersion))
        {
            draftVersion = observedVersion;
            Record("desktop-target-draft-observed", reply.Status, null);
        }
        if (lookupPosted && mode == "get")
        {
            if (!postedObserved)
            {
                postedObserved = true;
                Record("desktop-target-posted-observed", reply.Status, null);
            }
            else if (!armConsumed && File.Exists(armPath))
            {
                armConsumed = true;
                Record("target-get-delayed", null, null);
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(90), context.RequestAborted);
                    Record("target-get-fault-deadline", null, null);
                    context.Response.StatusCode = StatusCodes.Status504GatewayTimeout;
                }
                catch (OperationCanceledException) when (context.RequestAborted.IsCancellationRequested)
                {
                    timeoutConfirmed = true;
                    Record("target-get-cancelled", null, null);
                }
                return;
            }
        }

        context.Response.StatusCode = reply.Status;
        context.Response.ContentType = reply.ContentType;
        if (reply.Status != StatusCodes.Status204NoContent) context.Response.ContentLength = reply.Body.Length;
        if (reply.Body.Length > 0) await context.Response.Body.WriteAsync(reply.Body, context.RequestAborted);
        if (lookupPosted && !lookupRecovered && (timeoutConfirmed || replay is not null))
        {
            await context.Response.CompleteAsync();
            lookupRecovered = true;
            Record("desktop-lookup-returned-posted", reply.Status, fingerprint);
            if (replay is { } original)
            {
                replay = null;
                var repeated = await Send(new Uri(upstream, post), "POST", original.Authorization, original.Key,
                    original.ContentType, original.Body);
                var same = repeated.Status == 200 && MatchDocument(repeated.Body, 1, out _) &&
                    SHA256.HashData(repeated.Body).AsSpan().SequenceEqual(original.SuccessHash);
                Record("qa-identical-api-replay", repeated.Status, fingerprint, same);
            }
        }
    }
    catch (Exception error) when (error is HttpRequestException or IOException or OperationCanceledException or JsonException)
    {
        if (target) Record("checked-request-error", null, fingerprint);
        if (!context.Response.HasStarted && !context.RequestAborted.IsCancellationRequested)
            context.Response.StatusCode = StatusCodes.Status502BadGateway;
    }
    finally
    {
        if (gateHeld) gate.Release();
    }
});

await app.StartAsync();
Record("relay-ready", null, null);
await app.WaitForShutdownAsync();

async Task<Reply> Send(Uri destination, string method, string auth, string key, string? contentType, byte[]? body)
{
    if (api.HasExited || destination.Scheme != "https" || destination.Host != "localhost" || destination.Port != upstream.Port)
        throw new HttpRequestException("The verified QA API is no longer available.");
    using var message = new HttpRequestMessage(new HttpMethod(method), destination);
    if (auth.Length != 0) message.Headers.TryAddWithoutValidation("Authorization", auth);
    if (key.Length != 0) message.Headers.TryAddWithoutValidation("Idempotency-Key", key);
    if (body is not null)
    {
        message.Content = new ByteArrayContent(body);
        if (contentType is not null) message.Content.Headers.TryAddWithoutValidation("Content-Type", contentType);
    }
    using var response = await http.SendAsync(message, HttpCompletionOption.ResponseHeadersRead);
    var status = (int)response.StatusCode;
    if (status is >= 300 and < 400 || response.Content.Headers.ContentLength > maxBodyLength)
        throw new HttpRequestException("Unexpected upstream redirect or payload size.");
    using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
    await response.Content.LoadIntoBufferAsync(maxBodyLength, timeout.Token);
    return new Reply(status, response.Content.Headers.ContentType?.ToString(), await response.Content.ReadAsByteArrayAsync(timeout.Token));
}

bool MatchDocument(byte[] body, int expectedStatus, out string? version)
{
    using var parsed = JsonDocument.Parse(body);
    var document = parsed.RootElement;
    version = null;
    if (document.ValueKind != JsonValueKind.Object ||
        !document.TryGetProperty("id", out var docId) || !docId.TryGetInt64(out var documentId) || documentId != id ||
        !document.TryGetProperty("status", out var status) || !status.TryGetInt32(out var state) || state != expectedStatus ||
        !HasOriginal(document, "originalDocumentId") || StringProperty(document, "note") != note)
        return false;
    version = StringProperty(document, "rowVersion");
    return !string.IsNullOrEmpty(version);
}

bool HasOriginal(JsonElement element, string name) => element.ValueKind == JsonValueKind.Object &&
    element.TryGetProperty(name, out var field) && field.ValueKind == JsonValueKind.Number &&
    field.TryGetInt64(out var value) && value == originalId;

void Record(string eventName, int? status, string? keyFingerprint, bool? matchesOriginal = null)
{
    // Do not log credentials, request or response payloads, or the original idempotency key.
    lock (evidence)
        evidence.WriteLine(JsonSerializer.Serialize(new
        {
            fixture, draftId = id, originalId, upstream = upstream.AbsoluteUri, apiPid = api.Id,
            capturedAtUtc = DateTimeOffset.UtcNow, eventName, status, keyFingerprint, matchesOriginal
        }));
}

static bool SamePath(string? first, string second) => string.Equals(first, second, StringComparison.OrdinalIgnoreCase);

static string? StringProperty(JsonElement value, string property) =>
    value.ValueKind == JsonValueKind.Object && value.TryGetProperty(property, out var field) && field.ValueKind == JsonValueKind.String
        ? field.GetString() : null;

static Dictionary<string, string> ParseArguments(string[] values)
{
    var result = new Dictionary<string, string>(StringComparer.Ordinal);
    string[] required = ["--launch-manifest", "--draft-id", "--draft-note", "--original-id", "--listen-port", "--evidence", "--mode"];
    for (var index = 0; index < values.Length; index += 2)
    {
        var name = values[index];
        if ((!required.Contains(name) && name != "--arm-file") || index + 1 >= values.Length ||
            !result.TryAdd(name, values[index + 1]))
            throw new ArgumentException("Unrecognized, incomplete or repeated option.");
    }
    if (!required.All(result.ContainsKey)) throw new ArgumentException("Required QA relay options were not supplied.");
    return result;
}

static X509Certificate2 LoadTrustedCertificate()
{
    using var store = new X509Store(StoreName.My, StoreLocation.CurrentUser);
    store.Open(OpenFlags.ReadOnly);
    foreach (var candidate in store.Certificates)
    {
        using var chain = new X509Chain();
        if (candidate.HasPrivateKey && candidate.GetNameInfo(X509NameType.DnsName, false) == "localhost" && chain.Build(candidate))
            return candidate;
        candidate.Dispose();
    }
    throw new InvalidOperationException("No existing trusted localhost server certificate with private key.");
}

sealed record Reply(int Status, string? ContentType, byte[] Body);
sealed record Replay(string Authorization, string Key, string? ContentType, byte[] Body, byte[] SuccessHash);
