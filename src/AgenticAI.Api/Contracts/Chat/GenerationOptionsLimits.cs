namespace AgenticAI.Api.Contracts.Chat;

public static class GenerationOptionsLimits
{
    public const double MIN_TEMPERATURE = 0.0;
    public const double MAX_TEMPERATURE = 2.0;

    public const double MIN_TOP_P = 0.01;
    public const double MAX_TOP_P = 1.0;

    public const int MIN_TOP_K = 1;
    public const int MAX_TOP_K = 100;

    public const int MIN_OUTPUT_TOKENS = 1;
    public const int MAX_OUTPUT_TOKENS = 1024;

    public const int MIN_SEED = 0;
    public const int MAX_SEED = int.MaxValue;
}
