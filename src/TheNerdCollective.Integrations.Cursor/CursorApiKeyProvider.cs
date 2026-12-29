// Licensed under the Apache License, Version 2.0.

using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;

namespace TheNerdCollective.Integrations.Cursor;

public sealed class CursorApiKeyProvider : ICursorApiKeyProvider
{
    private readonly CursorOptions _options;
    private readonly ICursorApiKeyStore? _store;

    public CursorApiKeyProvider(IOptions<CursorOptions> options)
    {
        _options = options.Value;
        _store = null;
    }

    public CursorApiKeyProvider(IOptions<CursorOptions> options, IServiceProvider serviceProvider)
    {
        _options = options.Value;
        _store = serviceProvider.GetService<ICursorApiKeyStore>();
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