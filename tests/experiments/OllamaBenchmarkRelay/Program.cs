using System.Net;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;

using Microsoft.AspNetCore.Http.Features;

// Laboratory-only capture relay. Not a general-purpose reverse proxy.
// Deferred mode retains one sample until the client explicitly persists it.
const string MODEL = "qwen2.5:3b";
const string UPSTREAM = "http://127.0.0.1:11434";
const int PORT = 11436;
const int MAX_REQUEST_BYTES = 64 * 1024;
const int MAX_RESPONSE_BYTES = 8 * 1024 * 1024;

var builder = WebApplication.CreateBuilder(args);
builder.WebHost.ConfigureKestrel(options =>
{
    options.Listen(IPAddress.Loopback, PORT);
    options.Limits.MaxRequestBodySize = MAX_REQUEST_BYTES;
});

var app = builder.Build();
var directory = Path.Combine(Path.GetTempPath(),
    $"ollama-relay-{DateTime.UtcNow:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}");
Directory.CreateDirectory(directory);
var jsonOptions = new JsonSerializerOptions(JsonSerializerDefaults.Web)
{
    WriteIndented = true
};
using var gate = new SemaphoreSlim(1, 1);
using var client = new HttpClient(new SocketsHttpHandler
{
    UseProxy = false,
    AllowAutoRedirect = false,
    ConnectTimeout = TimeSpan.FromSeconds(5),
    MaxResponseDrainSize = 0
}) { Timeout = Timeout.InfiniteTimeSpan };
var captureCount = 0;
var deferred = app.Configuration.GetValue<bool>("Benchmark:DeferredCapture");
CapturedSample? pending = null;

app.MapGet("/__benchmark/health", () => Results.Json(new
{
    service = "OllamaBenchmarkRelay",
    upstream = UPSTREAM,
    model = MODEL,
    captureDirectory = directory,
    captureCount = Volatile.Read(ref captureCount),
    active = gate.CurrentCount == 0,
    captureMode = deferred ? "deferred-v1" : "calibration-v1",
    pendingCaptureIndex = Volatile.Read(ref pending)?.Index
}));

app.MapPost("/__benchmark/persist/{index:int}", async Task<IResult> (int index) =>
{
    if (!deferred || !gate.Wait(0))
    {
        return Results.Conflict(new { error = "Persistence requires an idle deferred relay." });
    }

    try
    {
        var capture = Volatile.Read(ref pending);
        if (capture is null || capture.Index != index)
        {
            return Results.Conflict(new { error = "Unexpected pending capture index." });
        }

        await PersistAsync(directory, capture, jsonOptions);
        Volatile.Write(ref pending, null);
        return Results.Ok(new { index, persisted = true });
    }
    finally
    {
        gate.Release();
    }
});

app.MapPost("/api/chat", async (HttpContext context) =>
{
    if (!gate.Wait(0))
    {
        context.Response.StatusCode = 409;
        await context.Response.WriteAsJsonAsync(new { error = "Concurrent capture is not allowed." });
        return;
    }

    if (Volatile.Read(ref pending) is not null)
    {
        gate.Release();
        context.Response.StatusCode = 409;
        await context.Response.WriteAsJsonAsync(new { error = "Persist the pending capture first." });
        return;
    }

    var index = Interlocked.Increment(ref captureCount);
    var startedAtUtc = DateTimeOffset.UtcNow;
    byte[]? original = null;
    byte[]? effective = null;
    int? upstreamStatus = null;
    string? contentType = null;
    bool? cpuOptionInserted = null;
    bool bodyReadComplete = false;
    string? error = null;
    using var body = new MemoryStream();
    using var deadline = CancellationTokenSource.CreateLinkedTokenSource(context.RequestAborted);
    deadline.CancelAfter(TimeSpan.FromSeconds(300));
    var token = deadline.Token;

    try
    {
        using var requestBytes = new MemoryStream();
        await context.Request.Body.CopyToAsync(requestBytes, token);
        original = requestBytes.ToArray();
        if (original.Length > MAX_REQUEST_BYTES)
        {
            throw new InvalidDataException("Request exceeded the capture limit.");
        }

        var payload = JsonNode.Parse(original) as JsonObject
            ?? throw new InvalidDataException("Expected a JSON object.");
        if (payload["model"]?.GetValue<string>() != MODEL)
        {
            throw new InvalidDataException("Only the pinned P01 model is allowed.");
        }

        var options = payload["options"] as JsonObject
            ?? throw new InvalidDataException("Expected an options object.");
        var gpu = options["num_gpu"];
        if (gpu is not null && gpu.GetValue<int>() != 0)
        {
            throw new InvalidDataException("Nonzero num_gpu is not allowed.");
        }

        cpuOptionInserted = gpu is null;
        if (cpuOptionInserted == true)
        {
            options["num_gpu"] = 0;
            effective = Encoding.UTF8.GetBytes(payload.ToJsonString());
        }
        else
        {
            effective = original;
        }

        using var request = new HttpRequestMessage(HttpMethod.Post, $"{UPSTREAM}/api/chat")
        {
            Content = new ByteArrayContent(effective)
        };
        request.Content.Headers.ContentType = new("application/json");
        using var response = await client.SendAsync(request,
            HttpCompletionOption.ResponseHeadersRead, token);
        upstreamStatus = (int)response.StatusCode;
        contentType = response.Content.Headers.ContentType?.ToString();
        context.Response.StatusCode = upstreamStatus.Value;
        context.Features.Get<IHttpResponseBodyFeature>()?.DisableBuffering();
        if (contentType is not null)
        {
            context.Response.ContentType = contentType;
        }

        // Preserve the entity bytes and flush each read. No response JSON rewrite.
        // In deferred mode, no sample disk writes occur during this request.
        await using var stream = await response.Content.ReadAsStreamAsync(token);
        var buffer = new byte[8192];
        while (true)
        {
            var read = await stream.ReadAsync(buffer.AsMemory(), token);
            if (read == 0)
            {
                bodyReadComplete = true;
                break;
            }
            if (body.Length + read > MAX_RESPONSE_BYTES)
            {
                throw new InvalidDataException("Response exceeded the capture limit.");
            }
            body.Write(buffer, 0, read);
            await context.Response.Body.WriteAsync(buffer.AsMemory(0, read), token);
            await context.Response.Body.FlushAsync(token);
        }
    }
    catch (Exception exception)
    {
        error = $"{exception.GetType().Name}: {exception.Message}";
        app.Logger.LogError(exception, "Capture {Index} failed.", index);
        if (context.Response.HasStarted || context.RequestAborted.IsCancellationRequested)
        {
            context.Abort();
        }
        else
        {
            context.Response.StatusCode = 502;
            await context.Response.WriteAsJsonAsync(new { error = "Benchmark relay failed; inspect capture.json." }, context.RequestAborted);
        }
    }
    finally
    {
        try
        {
            var capture = new CapturedSample
            {
                Index = index,
                StartedAtUtc = startedAtUtc,
                CompletedAtUtc = DateTimeOffset.UtcNow,
                UpstreamStatus = upstreamStatus,
                ContentType = contentType,
                CpuOptionInserted = cpuOptionInserted,
                BodyReadComplete = bodyReadComplete,
                Original = original,
                Effective = effective,
                Response = body.ToArray(),
                Error = error
            };
            if (deferred)
            {
                Volatile.Write(ref pending, capture);
            }
            else
            {
                await PersistAsync(directory, capture, jsonOptions);
            }
        }
        finally
        {
            gate.Release();
        }
    }
});

Console.WriteLine($"Capture directory: {directory}");
await app.RunAsync();

static string? Hash(byte[]? bytes) => bytes is null
    ? null
    : Convert.ToHexString(SHA256.HashData(bytes));


static async Task PersistAsync(string directory, CapturedSample capture, JsonSerializerOptions jsonOptions)
{
    var sample = Path.Combine(directory, $"{capture.Index:D4}");
    Directory.CreateDirectory(sample);
    if (capture.Original is not null)
    {
        await File.WriteAllBytesAsync(Path.Combine(sample, "request.json"), capture.Original);
    }
    if (capture.Effective is not null)
    {
        await File.WriteAllBytesAsync(Path.Combine(sample, "effective-request.json"), capture.Effective);
    }
    await File.WriteAllBytesAsync(Path.Combine(sample, "response.body"), capture.Response);
    var manifest = new
    {
        index = capture.Index,
        startedAtUtc = capture.StartedAtUtc,
        completedAtUtc = capture.CompletedAtUtc,
        upstreamStatus = capture.UpstreamStatus,
        contentType = capture.ContentType,
        cpuOptionInserted = capture.CpuOptionInserted,
        bodyReadComplete = capture.BodyReadComplete,
        requestSha256 = Hash(capture.Original),
        effectiveRequestSha256 = Hash(capture.Effective),
        responseSha256 = Hash(capture.Response),
        error = capture.Error
    };
    await File.WriteAllTextAsync(Path.Combine(sample, "capture.json"),
        JsonSerializer.Serialize(manifest, jsonOptions));
}

sealed class CapturedSample
{
    public int Index { get; init; }
    public DateTimeOffset StartedAtUtc { get; init; }
    public DateTimeOffset CompletedAtUtc { get; init; }
    public int? UpstreamStatus { get; init; }
    public string? ContentType { get; init; }
    public bool? CpuOptionInserted { get; init; }
    public bool BodyReadComplete { get; init; }
    public byte[]? Original { get; init; }
    public byte[]? Effective { get; init; }
    public required byte[] Response { get; init; }
    public string? Error { get; init; }
}
