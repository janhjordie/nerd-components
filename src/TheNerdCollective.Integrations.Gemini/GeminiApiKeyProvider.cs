// Licensed under the Apache License, Version 2.0.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace TheNerdCollective.Integrations.Gemini;

public sealed class GeminiApiKeyProvider : IGeminiApiKeyProvider
{
    private readonly GeminiOptions _options;
    private readonly IGeminiApiKeyStore? _store;

    public GeminiApiKeyProvider(IOptions<GeminiOptions> options)
    {
        _options = options.Value;
        _store = null;
    }

    public GeminiApiKeyProvider(IOptions<GeminiOptions> options, IServiceProvider serviceProvider)
    {
        _options = options.Value;
        _store = serviceProvider.GetService<IGeminiApiKeyStore>();
    }

    public async ValueTask<string?> GetApiKeyAsync(CancellationToken cancellationToken = default)
    {
        if (_store is not null)
        {
            string? stored = await _store.GetAsync(cancellationToken);
            if (!string.IsNullOrWhiteSpace(stored))
            {
                return stored;
            }
        }

        return string.IsNullOrWhiteSpace(_options.ApiKey) ? null : _options.ApiKey;
    }
}