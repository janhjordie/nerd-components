// Licensed under the Apache License, Version 2.0.

namespace TheNerdCollective.Integrations.Cursor;

public interface ICursorApiKeyStore
{
    ValueTask<string?> GetAsync(CancellationToken cancellationToken = default);
}