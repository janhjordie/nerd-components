// Licensed under the Apache License, Version 2.0.

using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace TheNerdCollective.Integrations.Cursor;

/// <summary>
/// Client for the Cursor Cloud Agents API (<c>POST /v1/agents</c>).
/// https://cursor.com/docs/cloud-agent/api/endpoints
/// </summary>
public sealed class CursorAgentsService
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private static readonly HashSet<string> TerminalRunStatuses = new(StringComparer.OrdinalIgnoreCase)
    {
        "FINISHED",
        "ERROR",
        "CANCELLED",
        "EXPIRED"
    };

    private readonly HttpClient _httpClient;
    private readonly CursorOptions _options;
    private readonly ICursorApiKeyProvider _apiKeyProvider;
    private readonly ICursorCallObserver? _observer;

    public CursorAgentsService(HttpClient httpClient, IOptions<CursorOptions> options)
        : this(httpClient, options, new CursorApiKeyProvider(options))
    {
    }

    public CursorAgentsService(
        HttpClient httpClient,
        IOptions<CursorOptions> options,
        ICursorApiKeyProvider apiKeyProvider)
        : this(httpClient, options, apiKeyProvider, observer: null)
    {
    }

    public CursorAgentsService(
        HttpClient httpClient,
        IOptions<CursorOptions> options,
        ICursorApiKeyProvider apiKeyProvider,
        ICursorCallObserver? observer)
    {
        _httpClient = httpClient;
        _options = options.Value;
        _apiKeyProvider = apiKeyProvider;
        _observer = observer;
        if (_httpClient.BaseAddress is null && Uri.TryCreate(_options.BaseUrl, UriKind.Absolute, out var baseUri))
        {
            _httpClient.BaseAddress = baseUri;
        }
    }

    public async ValueTask<bool> IsConfiguredAsync(CancellationToken cancellationToken = default)
        => !string.IsNullOrWhiteSpace(await _apiKeyProvider.GetApiKeyAsync(cancellationToken));

    public async Task<IReadOnlyList<CursorModelInfo>> ListModelsAsync(CancellationToken cancellationToken = default)
    {
        using HttpResponseMessage response = await SendAuthenticatedAsync(
            HttpMethod.Get,
            "v1/models",
            content: null,
            cancellationToken).ConfigureAwait(false);

        string payload = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
        if (!response.IsSuccessStatusCode)
        {
            throw new InvalidOperationException($"cursor_models_{(int)response.StatusCode}:{payload[..Math.Min(200, payload.Length)]}");
        }

        var parsed = JsonSerializer.Deserialize<ModelsListBody>(payload, SerializerOptions)
            ?? throw new InvalidOperationException("cursor_models_invalid_response");

        return parsed.Items?
            .Select(item => new CursorModelInfo
            {
                Id = item.Id ?? "",
                DisplayName = item.DisplayName ?? item.Id ?? "",
                Description = item.Description,
                Aliases = item.Aliases ?? []
            })
            .Where(m => !string.IsNullOrEmpty(m.Id))
            .ToList() ?? [];
    }

    /// <summary>
    /// Creates a no-repo cloud agent, waits for the first run to finish, and returns the assistant text.
    /// </summary>
    public Task<CursorPromptResult> PromptAsync(
        CursorPromptRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (string.IsNullOrWhiteSpace(request.Text))
        {
            throw new ArgumentException("Prompt text is required.", nameof(request));
        }

        if (request.Images.Count > 5)
        {
            throw new ArgumentException("At most 5 images are allowed per prompt.", nameof(request));
        }

        return PromptInternalAsync(request, cancellationToken);
    }

    private async Task<CursorPromptResult> PromptInternalAsync(
        CursorPromptRequest request,
        CancellationToken cancellationToken)
    {
        string modelId = request.Model ?? _options.DefaultModel;
        string? apiKey = await _apiKeyProvider.GetApiKeyAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return new CursorPromptResult { Error = "missing_api_key", ModelUsed = modelId };
        }

        var createBody = new CreateAgentBody
        {
            Name = string.IsNullOrWhiteSpace(request.AgentName)
                ? "nerd-components-prompt"
                : request.AgentName.Trim()[..Math.Min(100, request.AgentName.Trim().Length)],
            Mode = request.Mode,
            Model = new ModelBody
            {
                Id = modelId,
                Params = request.ModelParams.Count > 0
                    ? request.ModelParams.Select(p => new ModelParamBody { Id = p.Id, Value = p.Value }).ToList()
                    : null
            },
            Prompt = new PromptBody
            {
                Text = request.Text,
                Images = request.Images.Count > 0
                    ? request.Images.Select(img => new ImageBody
                    {
                        Data = Convert.ToBase64String(img.Data),
                        MimeType = img.MimeType
                    }).ToList()
                    : null
            }
        };

        string agentId;
        string runId;
        try
        {
            using HttpResponseMessage createResponse = await SendAuthenticatedAsync(
                HttpMethod.Post,
                "v1/agents",
                JsonContent.Create(createBody, options: SerializerOptions),
                cancellationToken,
                apiKey).ConfigureAwait(false);

            string createPayload = await createResponse.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!createResponse.IsSuccessStatusCode)
            {
                Notify(modelId, "", "", "CREATE_FAILED", false, null, $"http_{(int)createResponse.StatusCode}");
                return new CursorPromptResult
                {
                    Error = $"cursor_{(int)createResponse.StatusCode}:{createPayload[..Math.Min(200, createPayload.Length)]}",
                    ModelUsed = modelId
                };
            }

            var created = JsonSerializer.Deserialize<CreateAgentResponse>(createPayload, SerializerOptions);
            agentId = created?.Agent?.Id ?? created?.Run?.AgentId ?? "";
            runId = created?.Run?.Id ?? created?.Agent?.LatestRunId ?? "";
            if (string.IsNullOrEmpty(agentId) || string.IsNullOrEmpty(runId))
            {
                Notify(modelId, agentId, runId, "CREATE_PARSE", false, null, "missing_ids");
                return new CursorPromptResult { Error = "missing_agent_or_run_id", ModelUsed = modelId };
            }
        }
        catch (Exception ex)
        {
            Notify(modelId, "", "", "CREATE_EXCEPTION", false, null, ex.GetType().Name);
            return new CursorPromptResult { Error = ex.Message, ModelUsed = modelId };
        }

        try
        {
            RunBody? run = await PollRunAsync(agentId, runId, apiKey, cancellationToken).ConfigureAwait(false);
            if (run is null)
            {
                Notify(modelId, agentId, runId, "TIMEOUT", false, null, "poll_timeout");
                return new CursorPromptResult
                {
                    Error = "run_timeout",
                    AgentId = agentId,
                    RunId = runId,
                    ModelUsed = modelId
                };
            }

            bool success = string.Equals(run.Status, "FINISHED", StringComparison.OrdinalIgnoreCase)
                && !string.IsNullOrWhiteSpace(run.Result);
            Notify(modelId, agentId, runId, run.Status ?? "UNKNOWN", success, run.DurationMs, success ? null : run.Status);

            return new CursorPromptResult
            {
                Text = run.Result,
                Error = success ? null : run.Status?.ToLowerInvariant() ?? "run_failed",
                AgentId = agentId,
                RunId = runId,
                RunStatus = run.Status ?? "",
                ModelUsed = modelId,
                DurationMs = run.DurationMs
            };
        }
        finally
        {
            if (_options.ArchiveAgentAfterPrompt)
            {
                try
                {
                    await SendAuthenticatedAsync(
                        HttpMethod.Post,
                        $"v1/agents/{Uri.EscapeDataString(agentId)}/archive",
                        content: null,
                        cancellationToken,
                        apiKey).ConfigureAwait(false);
                }
                catch
                {
                    // Best-effort cleanup.
                }
            }
        }
    }

    private async Task<RunBody?> PollRunAsync(
        string agentId,
        string runId,
        string apiKey,
        CancellationToken cancellationToken)
    {
        var deadline = DateTimeOffset.UtcNow.AddSeconds(Math.Max(5, _options.MaxWaitSeconds));
        var delay = TimeSpan.FromMilliseconds(Math.Max(250, _options.PollIntervalMilliseconds));

        while (DateTimeOffset.UtcNow < deadline)
        {
            using HttpResponseMessage response = await SendAuthenticatedAsync(
                HttpMethod.Get,
                $"v1/agents/{Uri.EscapeDataString(agentId)}/runs/{Uri.EscapeDataString(runId)}",
                content: null,
                cancellationToken,
                apiKey).ConfigureAwait(false);

            string payload = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
            if (!response.IsSuccessStatusCode)
            {
                await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
                continue;
            }

            var run = JsonSerializer.Deserialize<RunBody>(payload, SerializerOptions);
            if (run?.Status is not null && TerminalRunStatuses.Contains(run.Status))
            {
                return run;
            }

            await Task.Delay(delay, cancellationToken).ConfigureAwait(false);
        }

        return null;
    }

    private Task<HttpResponseMessage> SendAuthenticatedAsync(
        HttpMethod method,
        string relativeUrl,
        HttpContent? content,
        CancellationToken cancellationToken,
        string? apiKeyOverride = null) =>
        SendAuthenticatedAsync(method, relativeUrl, content, cancellationToken, apiKeyOverride, attempt: 0);

    private async Task<HttpResponseMessage> SendAuthenticatedAsync(
        HttpMethod method,
        string relativeUrl,
        HttpContent? content,
        CancellationToken cancellationToken,
        string? apiKeyOverride,
        int attempt)
    {
        string? apiKey = apiKeyOverride ?? await _apiKeyProvider.GetApiKeyAsync(cancellationToken).ConfigureAwait(false);
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            throw new InvalidOperationException("missing_api_key");
        }

        using var request = new HttpRequestMessage(method, relativeUrl);
        request.Content = content;
        string credentials = Convert.ToBase64String(Encoding.UTF8.GetBytes($"{apiKey}:"));
        request.Headers.Authorization = new AuthenticationHeaderValue("Basic", credentials);

        HttpResponseMessage response = await _httpClient.SendAsync(request, cancellationToken).ConfigureAwait(false);
        if ((int)response.StatusCode == 429 && attempt < 3)
        {
            await Task.Delay(TimeSpan.FromSeconds(Math.Pow(2, attempt + 1)), cancellationToken).ConfigureAwait(false);
            response.Dispose();
            return await SendAuthenticatedAsync(method, relativeUrl, content, cancellationToken, apiKey, attempt + 1)
                .ConfigureAwait(false);
        }

        return response;
    }

    private void Notify(
        string modelId,
        string agentId,
        string runId,
        string status,
        bool succeeded,
        int? durationMs,
        string? errorCode)
    {
        _observer?.OnCompleted(new CursorCallTelemetry(modelId, agentId, runId, status, succeeded, durationMs, errorCode));
    }

    private sealed class CreateAgentBody
    {
        public PromptBody? Prompt { get; set; }

        public ModelBody? Model { get; set; }

        public string? Name { get; set; }

        public string? Mode { get; set; }
    }

    private sealed class PromptBody
    {
        public string? Text { get; set; }

        public List<ImageBody>? Images { get; set; }
    }

    private sealed class ImageBody
    {
        public string? Data { get; set; }

        public string? MimeType { get; set; }
    }

    private sealed class ModelBody
    {
        public string? Id { get; set; }

        public List<ModelParamBody>? Params { get; set; }
    }

    private sealed class ModelParamBody
    {
        public string? Id { get; set; }

        public string? Value { get; set; }
    }

    private sealed class CreateAgentResponse
    {
        public AgentBody? Agent { get; set; }

        public RunBody? Run { get; set; }
    }

    private sealed class AgentBody
    {
        public string? Id { get; set; }

        public string? LatestRunId { get; set; }
    }

    private sealed class RunBody
    {
        public string? Id { get; set; }

        public string? AgentId { get; set; }

        public string? Status { get; set; }

        public string? Result { get; set; }

        public int? DurationMs { get; set; }
    }

    private sealed class ModelsListBody
    {
        public List<ModelItemBody>? Items { get; set; }
    }

    private sealed class ModelItemBody
    {
        public string? Id { get; set; }

        public string? DisplayName { get; set; }

        public string? Description { get; set; }

        public List<string>? Aliases { get; set; }
    }
}