// Licensed under the Apache License, Version 2.0.

namespace TheNerdCollective.Integrations.Gemini;

/// <summary>
/// Optional telemetry hook for Gemini API usage (implemented by the host application).
/// </summary>
public interface IGeminiCallObserver
{
    void OnCompleted(GeminiCallTelemetry telemetry);
}

/// <summary>
/// Summary of a single Gemini generateContent call.
/// </summary>
public sealed record GeminiCallTelemetry(
    string Model,
    bool Succeeded,
    int TotalTokenCount,
    string? ErrorCode);