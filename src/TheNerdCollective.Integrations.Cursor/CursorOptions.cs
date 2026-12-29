// Licensed under the Apache License, Version 2.0.

namespace TheNerdCollective.Integrations.Cursor;

/// <summary>
/// Configuration for the Cursor Cloud Agents API. Bind from the "Cursor" configuration section.
/// API keys belong in the host app (user secrets, environment variables) — not in this package.
/// </summary>
public sealed class CursorOptions
{
    /// <summary>
    /// Gets or sets the Cursor API key (Dashboard → Integrations, or team service account).
    /// </summary>
    public string ApiKey { get; set; } = string.Empty;

    /// <summary>
    /// Gets or sets the API root URL.
    /// </summary>
    public string BaseUrl { get; set; } = "https://api.cursor.com/";

    /// <summary>
    /// Gets or sets the default model id (e.g. composer-2.5).
    /// </summary>
    public string DefaultModel { get; set; } = "composer-2.5";

    /// <summary>
    /// Gets or sets the polling interval while waiting for a run to finish.
    /// </summary>
    public int PollIntervalMilliseconds { get; set; } = 1500;

    /// <summary>
    /// Gets or sets the maximum time to wait for a run before timing out.
    /// </summary>
    public int MaxWaitSeconds { get; set; } = 300;

    /// <summary>
    /// Gets or sets whether one-shot prompts archive the cloud agent after completion.
    /// </summary>
    public bool ArchiveAgentAfterPrompt { get; set; } = true;
}