// Licensed under the Apache License, Version 2.0.

namespace TheNerdCollective.Integrations.Gemini;

/// <summary>
/// Options for a single generateContent call.
/// </summary>
public sealed class GeminiGenerateRequest
{
    public IReadOnlyList<GeminiContentPart> Parts { get; init; } = [];

    /// <summary>
    /// When set, overrides <see cref="GeminiOptions.DefaultModel"/>.
    /// </summary>
    public string? Model { get; init; }

    public double? Temperature { get; init; }

    /// <summary>
    /// When true, sets responseMimeType to application/json on the API request.
    /// </summary>
    public bool JsonResponse { get; init; }

    /// <summary>
    /// When true, retries once with <see cref="GeminiOptions.FallbackModel"/> if the primary model fails.
    /// </summary>
    public bool UseFallbackModel { get; init; } = true;
}