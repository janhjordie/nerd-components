// Licensed under the Apache License, Version 2.0.

namespace TheNerdCollective.Integrations.Cursor;

/// <summary>
/// Per-model parameter for <c>model.params</c> on create-agent requests.
/// </summary>
public sealed record CursorModelParam(string Id, string Value);