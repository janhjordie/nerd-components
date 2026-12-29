// Licensed under the Apache License, Version 2.0.

namespace TheNerdCollective.Integrations.Cursor;

public sealed class CursorModelInfo
{
    public string Id { get; init; } = "";

    public string DisplayName { get; init; } = "";

    public string? Description { get; init; }

    public IReadOnlyList<string> Aliases { get; init; } = [];
}