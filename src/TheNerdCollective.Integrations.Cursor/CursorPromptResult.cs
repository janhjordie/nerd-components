// Licensed under the Apache License, Version 2.0.

namespace TheNerdCollective.Integrations.Cursor;

public sealed class CursorPromptResult
{
    public bool Succeeded => string.IsNullOrEmpty(Error) && !string.IsNullOrEmpty(Text);

    public string? Text { get; init; }

    public string? Error { get; init; }

    public string AgentId { get; init; } = "";

    public string RunId { get; init; } = "";

    public string RunStatus { get; init; } = "";

    public string ModelUsed { get; init; } = "";

    public int? DurationMs { get; init; }
}