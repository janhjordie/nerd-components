// Licensed under the Apache License, Version 2.0.

namespace TheNerdCollective.Integrations.Gemini;

public sealed class GeminiGenerateResult
{
    public bool Succeeded => string.IsNullOrEmpty(Error) && !string.IsNullOrEmpty(Text);

    public string? Text { get; init; }

    public string? Error { get; init; }

    public int StatusCode { get; init; }

    public string ModelUsed { get; init; } = "";

    public int TotalTokenCount { get; init; }
}