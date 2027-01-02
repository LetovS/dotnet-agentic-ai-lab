using AgenticAI.Api.Options;

using Xunit;

namespace AgenticAI.Api.Tests.TestData.Reliability;

public sealed class InvalidReliabilityOptionsData
    : TheoryData<string, int>
{
    public InvalidReliabilityOptionsData()
    {
        Add(nameof(ReliabilityOptions.RequestTimeoutSeconds), 0);
        Add(nameof(ReliabilityOptions.RequestTimeoutSeconds), 901);

        Add(nameof(ReliabilityOptions.ConnectTimeoutSeconds), 0);
        Add(nameof(ReliabilityOptions.ConnectTimeoutSeconds), 61);

        Add(nameof(ReliabilityOptions.MaxRetries), -1);
        Add(nameof(ReliabilityOptions.MaxRetries), 3);

        Add(nameof(ReliabilityOptions.RetryDelayMilliseconds), 0);
        Add(nameof(ReliabilityOptions.RetryDelayMilliseconds), 5001);
    }
}
