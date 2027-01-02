using System.ComponentModel.DataAnnotations;

namespace AgenticAI.Api.Options;

public sealed class ReliabilityOptions
{
    public const string SECTION_NAME = "AI:Reliability";

    public const int DEFAULT_REQUEST_TIMEOUT_SECONDS = 180;

    public const int DEFAULT_CONNECT_TIMEOUT_SECONDS = 5;

    public const int DEFAULT_MAX_RETRIES = 1;

    public const int DEFAULT_RETRY_DELAY_MILLISECONDS = 250;

    [Range(1, 900)]
    public int RequestTimeoutSeconds { get; set; }
        = DEFAULT_REQUEST_TIMEOUT_SECONDS;

    [Range(1, 60)]
    public int ConnectTimeoutSeconds { get; set; }
        = DEFAULT_CONNECT_TIMEOUT_SECONDS;

    [Range(0, 2)]
    public int MaxRetries { get; set; }
        = DEFAULT_MAX_RETRIES;

    [Range(1, 5000)]
    public int RetryDelayMilliseconds { get; set; }
        = DEFAULT_RETRY_DELAY_MILLISECONDS;
}
