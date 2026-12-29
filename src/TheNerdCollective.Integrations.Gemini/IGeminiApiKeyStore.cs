// Licensed under the Apache License, Version 2.0.

namespace TheNerdCollective.Integrations.Gemini;

/// <summary>
/// Optional persistent store for a Gemini API key (implemented by the host application).
/// </summary>
public interface IGeminiApiKeyStore
{
    ValueTask<string?> GetAsync(CancellationToken cancellationToken = default);
}