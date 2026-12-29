// Licensed under the Apache License, Version 2.0.

namespace TheNerdCollective.Integrations.Cursor;

public interface ICursorCallObserver
{
    void OnCompleted(CursorCallTelemetry telemetry);
}

public sealed record CursorCallTelemetry(
    string ModelId,
    string AgentId,
    string RunId,
    string RunStatus,
    bool Succeeded,
    int? DurationMs,
    string? ErrorCode);