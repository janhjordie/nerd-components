// Licensed under the Apache License, Version 2.0.

namespace TheNerdCollective.Integrations.Cursor;

public sealed class CursorPromptRequest
{
    public required string Text { get; init; }

    public IReadOnlyList<CursorPromptImage> Images { get; init; } = [];

    public string? Model { get; init; }

    public IReadOnlyList<CursorModelParam> ModelParams { get; init; } = [];

    /// <summary>
    /// Cloud agent mode for the initial run: <c>agent</c> (default) or <c>plan</c>.
    /// </summary>
    public string Mode { get; init; } = "plan";

    public string? AgentName { get; init; }
}