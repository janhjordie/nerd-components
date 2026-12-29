// Licensed under the Apache License, Version 2.0.

namespace TheNerdCollective.Integrations.Gemini;

/// <summary>
/// Configuration for the Google Generative Language API. Bind from the "Gemini" configuration section.
/// Store API keys in the host application (user secrets, environment variables) — not in this package.
/// </summary>
public sealed class GeminiOptions
{
    /// <summary>
    /// Gets or sets the Gemini API key. Prefer <see cref="IGeminiApiKeyProvider"/> for production secrets.
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the API root URL. Defaults to the public Generative Language API v1beta endpoint.
    /// </summary>
    public string BaseUrl { get; set; } = "https://generativelanguage.googleapis.com/";

    /// <summary>
    /// Gets or sets the default model id (e.g. gemini-3.5-flash-lite).
    /// </summary>
    public string DefaultModel { get; set; } = "gemini-3.5-flash-lite";

    /// <summary>
    /// Gets or sets the fallback model when the primary model fails.
    /// </summary>
    public string FallbackModel { get; set; } = "gemini-flash-latest";

    /// <summary>
    /// Gets or sets the default sampling temperature for generation requests.
    /// </summary>
    public double Temperature { get; set; } = 0.2;
}