// Licensed under the Apache License, Version 2.0.

namespace TheNerdCollective.Integrations.Cursor;

public interface ICursorApiKeyProvider
{
    ValueTask<string?> GetApiKeyAsync(CancellationToken cancellationToken = default);
}