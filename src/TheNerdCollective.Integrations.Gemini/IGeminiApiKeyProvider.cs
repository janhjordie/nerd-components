// Licensed under the Apache License, Version 2.0.

namespace TheNerdCollective.Integrations.Gemini;

/// <summary>
/// Resolves the Gemini API key from configuration or a secure store in the host app.
/// </summary>
public interface IGeminiApiKeyProvider
{
    ValueTask<string?> GetApiKeyAsync(CancellationToken cancellationToken = default);
}