using System.Text.Json;

const string PRIVATE_ERROR = "FAULT_TEST_PRIVATE_DETAIL";

var builder = WebApplication.CreateBuilder(args);
var app = builder.Build();

var supportedModes = new HashSet<string>(StringComparer.Ordinal)
{
    "timeout-after-first-delta",
    "invalid-response-before-delta",
    "invalid-response-after-delta",
    "retry-recovery",
    "retry-exhaustion"
};

var currentRun = new FaultRun("timeout-after-first-delta");

// ------------------------------------------------------------
// Experiment management
// ------------------------------------------------------------

app.MapPost("/__fault/reset", (FaultResetRequest request) =>
{
    if (request.Mode is null ||
        !supportedModes.Contains(request.Mode))
    {
        return Results.BadRequest(new
        {
            error = "Unsupported fault mode."
        });
    }

    var run = new FaultRun(request.Mode);

    Interlocked.Exchange(ref currentRun, run);

    app.Logger.LogInformation(
        "Fault scenario reset. Mode: {Mode}, RunId: {RunId}",
        run.Mode,
        run.Id);

    return Results.Ok(run.GetSnapshot());
});

app.MapGet("/__fault/stats", () =>
{
    var run = Volatile.Read(ref currentRun);

    return Results.Ok(run.GetSnapshot());
});

// ------------------------------------------------------------
// Ollama-compatible Chat API
// ------------------------------------------------------------

app.MapPost("/api/chat", async (HttpContext context) =>
{
    var cancellationToken = context.RequestAborted;

    var run = Volatile.Read(ref currentRun);

    using var request = await JsonDocument.ParseAsync(
        context.Request.Body,
        cancellationToken: cancellationToken);

    var model = request.RootElement
        .GetProperty("model")
        .GetString();

    var attempt = run.RegisterRequest(
        request.RootElement.GetRawText());

    app.Logger.LogInformation(
        "Mode: {Mode}, RunId: {RunId}, Attempt: {Attempt}",
        run.Mode,
        run.Id,
        attempt);

    try
    {
        // ----------------------------------------------------
        // Transient overload and retry exhaustion
        // ----------------------------------------------------

        if (run.Mode == "retry-exhaustion" ||
            (run.Mode == "retry-recovery" && attempt == 1))
        {
            context.Response.StatusCode =
                StatusCodes.Status503ServiceUnavailable;

            await context.Response.WriteAsJsonAsync(
                new
                {
                    error = PRIVATE_ERROR
                },
                cancellationToken: cancellationToken);

            app.Logger.LogInformation(
                "Injected HTTP 503. Attempt: {Attempt}",
                attempt);

            return;
        }

        context.Response.StatusCode = StatusCodes.Status200OK;

        context.Response.ContentType = "application/x-ndjson";

        switch (run.Mode)
        {
            // ------------------------------------------------
            // Timeout after first delta
            // ------------------------------------------------

            case "timeout-after-first-delta":

                await WriteChunkAsync(
                    context,
                    model,
                    "Partial response",
                    done: false,
                    cancellationToken);

                app.Logger.LogInformation(
                    "First delta sent. Injecting response stall.");

                await Task.Delay(
                    TimeSpan.FromSeconds(10),
                    cancellationToken);

                await WriteChunkAsync(
                    context,
                    model,
                    "Completed response",
                    done: true,
                    cancellationToken);

                break;

            // ------------------------------------------------
            // Invalid response before first delta
            // ------------------------------------------------

            case "invalid-response-before-delta":

                await WriteInvalidChunkAsync(
                    context,
                    cancellationToken);

                app.Logger.LogInformation(
                    "Injected malformed JSON before delta.");

                break;

            // ------------------------------------------------
            // Invalid response after first delta
            // ------------------------------------------------

            case "invalid-response-after-delta":

                await WriteChunkAsync(
                    context,
                    model,
                    "Partial response",
                    done: false,
                    cancellationToken);

                await Task.Delay(
                    TimeSpan.FromMilliseconds(100),
                    cancellationToken);

                await WriteInvalidChunkAsync(
                    context,
                    cancellationToken);

                app.Logger.LogInformation(
                    "Injected malformed JSON after delta.");

                break;

            // ------------------------------------------------
            // Successful response after transient overload
            // ------------------------------------------------

            case "retry-recovery":

                await WriteChunkAsync(
                    context,
                    model,
                    "Recovery response",
                    done: false,
                    cancellationToken);

                await WriteChunkAsync(
                    context,
                    model,
                    string.Empty,
                    done: true,
                    cancellationToken);

                app.Logger.LogInformation(
                    "Successful recovery. Attempt: {Attempt}",
                    attempt);

                break;

            default:

                throw new InvalidOperationException(
                    $"Unsupported fault mode: {run.Mode}");
        }
    }
    catch (OperationCanceledException)
        when (cancellationToken.IsCancellationRequested)
    {
        app.Logger.LogInformation(
            "Upstream HTTP request was cancelled.");
    }
});

app.Run();

// ------------------------------------------------------------
// NDJSON helpers
// ------------------------------------------------------------

static async Task WriteChunkAsync(
    HttpContext context,
    string? model,
    string text,
    bool done,
    CancellationToken cancellationToken)
{
    var json = JsonSerializer.Serialize(new
    {
        model,
        created_at = DateTimeOffset.UtcNow.ToString("O"),
        message = new
        {
            role = "assistant",
            content = text
        },
        done,
        done_reason = done ? "stop" : null
    });

    await context.Response.WriteAsync(
        json + "\n",
        cancellationToken);

    await context.Response.Body.FlushAsync(
        cancellationToken);
}

static async Task WriteInvalidChunkAsync(
    HttpContext context,
    CancellationToken cancellationToken)
{
    await context.Response.WriteAsync(
        "{FAULT_TEST_PRIVATE_DETAIL}\n",
        cancellationToken);

    await context.Response.Body.FlushAsync(
        cancellationToken);
}

// ------------------------------------------------------------
// Experiment contracts and state
// ------------------------------------------------------------

internal sealed class FaultResetRequest
{
    public string? Mode { get; set; }
}

internal sealed class FaultRun
{
    private readonly object _syncRoot = new();

    private int _attempts;

    private string? _firstRequestBody;

    private bool _sameRequestBody = true;

    public FaultRun(string mode)
    {
        Id = Guid.NewGuid().ToString("N");

        Mode = mode;
    }

    public string Id { get; }

    public string Mode { get; }

    public int RegisterRequest(string requestBody)
    {
        lock (_syncRoot)
        {
            _attempts++;

            if (_attempts == 1)
            {
                _firstRequestBody = requestBody;
            }
            else
            {
                _sameRequestBody &=
                    string.Equals(
                        _firstRequestBody,
                        requestBody,
                        StringComparison.Ordinal);
            }

            return _attempts;
        }
    }

    public object GetSnapshot()
    {
        lock (_syncRoot)
        {
            return new
            {
                runId = Id,
                mode = Mode,
                attempts = _attempts,
                sameRequestBody =
                    _attempts > 0 && _sameRequestBody
            };
        }
    }
}
