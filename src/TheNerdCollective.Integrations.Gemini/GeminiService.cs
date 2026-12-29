// Licensed under the Apache License, Version 2.0.

using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.Extensions.Options;

namespace TheNerdCollective.Integrations.Gemini;

/// <summary>
/// Client for the Google Generative Language API <c>generateContent</c> endpoint.
/// https://ai.google.dev/api/generate-content
/// </summary>
public sealed class GeminiService
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull
    };

    private readonly HttpClient _httpClient;
    private readonly GeminiOptions _options;
    private readonly IGeminiApiKeyProvider _apiKeyProvider;
    private readonly IGeminiCallObserver? _observer;

    public GeminiService(HttpClient httpClient, IOptions<GeminiOptions> options)
        : this(httpClient, options, new GeminiApiKeyProvider(options))
    {
    }

    public GeminiService(
        HttpClient httpClient,
        IOptions<GeminiOptions> options,
        IGeminiApiKeyProvider apiKeyProvider)
        : this(httpClient, options, apiKeyProvider, observer: null)
    {
    }

    public GeminiService(
        HttpClient httpClient,
        IOptions<GeminiOptions> options,
        IGeminiApiKeyProvider apiKeyProvider,
        IGeminiCallObserver? observer)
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

    public Task<GeminiGenerateResult> GenerateTextAsync(
        string prompt,
        bool jsonResponse = false,
        CancellationToken cancellationToken = default) =>
        GenerateAsync(
            new GeminiGenerateRequest
            {
                Parts = [GeminiContentPart.FromText(prompt)],
                JsonResponse = jsonResponse
            },
            cancellationToken);

    public Task<GeminiGenerateResult> GenerateAsync(
        GeminiGenerateRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.Parts.Count == 0)
        {
            throw new ArgumentException("At least one content part is required.", nameof(request));
        }

        string primaryModel = request.Model ?? _options.DefaultModel;
        return GenerateWithOptionalFallbackAsync(request, primaryModel, cancellationToken);
    }

    private async Task<GeminiGenerateResult> GenerateWithOptionalFallbackAsync(
        GeminiGenerateRequest request,
        string model,
        CancellationToken cancellationToken)
    {
        GeminiGenerateResult primary = await GenerateOnceAsync(request, model, cancellationToken);
        if (primary.Succeeded || !request.UseFallbackModel)
        {
            return primary;
        }

        string fallback = _options.FallbackModel;
        if (string.Equals(model, fallback, StringComparison.OrdinalIgnoreCase))
        {
            return primary;
        }

        return await GenerateOnceAsync(request, fallback, cancellationToken);
    }

    private async Task<GeminiGenerateResult> GenerateOnceAsync(
        GeminiGenerateRequest request,
        string model,
        CancellationToken cancellationToken)
    {
        string? apiKey = await _apiKeyProvider.GetApiKeyAsync(cancellationToken);
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return new GeminiGenerateResult { Error = "missing_api_key", ModelUsed = model };
        }

        var body = new GenerateContentBody
        {
            Contents =
            [
                new ContentBody
                {
                    Parts = request.Parts.Select(ToApiPart).ToList()
                }
            ],
            GenerationConfig = new GenerationConfigBody
            {
                Temperature = request.Temperature ?? _options.Temperature,
                ResponseMimeType = request.JsonResponse ? "application/json" : null
            }
        };

        using var httpRequest = new HttpRequestMessage(
            HttpMethod.Post,
            $"v1beta/models/{Uri.EscapeDataString(model)}:generateContent");
        httpRequest.Headers.Add("x-goog-api-key", apiKey);
        httpRequest.Content = JsonContent.Create(body, options: SerializerOptions);

        HttpResponseMessage response;
        try
        {
            response = await _httpClient.SendAsync(httpRequest, cancellationToken);
        }
        catch (Exception ex)
        {
            Notify(model, succeeded: false, tokens: 0, error: ex.GetType().Name);
            return new GeminiGenerateResult { Error = ex.Message, ModelUsed = model };
        }

        using (response)
        {
            string payload = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                Notify(model, succeeded: false, tokens: 0, error: $"http_{(int)response.StatusCode}");
                return new GeminiGenerateResult
                {
                    Error = $"gemini_{(int)response.StatusCode}:{payload[..Math.Min(200, payload.Length)]}",
                    StatusCode = (int)response.StatusCode,
                    ModelUsed = model
                };
            }

            ApiResponse? parsed;
            try
            {
                parsed = JsonSerializer.Deserialize<ApiResponse>(payload, SerializerOptions);
            }
            catch
            {
                Notify(model, succeeded: false, tokens: 0, error: "invalid_json");
                return new GeminiGenerateResult { Error = "invalid_response", ModelUsed = model, StatusCode = (int)response.StatusCode };
            }

            int tokens = parsed?.UsageMetadata?.TotalTokenCount ?? 0;
            string? text = parsed?.Candidates?.FirstOrDefault()?.Content?.Parts?.FirstOrDefault()?.Text;
            if (string.IsNullOrWhiteSpace(text))
            {
                Notify(model, succeeded: false, tokens, error: "empty_response");
                return new GeminiGenerateResult
                {
                    Error = "empty_response",
                    ModelUsed = model,
                    StatusCode = (int)response.StatusCode,
                    TotalTokenCount = tokens
                };
            }

            Notify(model, succeeded: true, tokens, error: null);
            return new GeminiGenerateResult
            {
                Text = text,
                ModelUsed = model,
                StatusCode = (int)response.StatusCode,
                TotalTokenCount = tokens
            };
        }
    }

    private void Notify(string model, bool succeeded, int tokens, string? error)
    {
        _observer?.OnCompleted(new GeminiCallTelemetry(model, succeeded, tokens, error));
    }

    private static PartBody ToApiPart(GeminiContentPart part) =>
        part switch
        {
            GeminiContentPart.TextPart text => new PartBody { Text = text.Text },
            GeminiContentPart.InlineImagePart image => new PartBody
            {
                InlineData = new InlineDataBody
                {
                    MimeType = image.MimeType,
                    Data = Convert.ToBase64String(image.Data)
                }
            },
            _ => throw new ArgumentOutOfRangeException(nameof(part))
        };

    private sealed class GenerateContentBody
    {
        public List<ContentBody> Contents { get; set; } = [];

        public GenerationConfigBody? GenerationConfig { get; set; }
    }

    private sealed class ContentBody
    {
        public List<PartBody> Parts { get; set; } = [];
    }

    private sealed class PartBody
    {
        public string? Text { get; set; }

        public InlineDataBody? InlineData { get; set; }
    }

    private sealed class InlineDataBody
    {
        public string MimeType { get; set; } = "";

        public string Data { get; set; } = "";
    }

    private sealed class GenerationConfigBody
    {
        public double? Temperature { get; set; }

        [JsonPropertyName("responseMimeType")]
        public string? ResponseMimeType { get; set; }
    }

    private sealed class ApiResponse
    {
        public List<CandidateBody>? Candidates { get; set; }

        public UsageMetadataBody? UsageMetadata { get; set; }
    }

    private sealed class CandidateBody
    {
        public ContentBody? Content { get; set; }
    }

    private sealed class UsageMetadataBody
    {
        public int TotalTokenCount { get; set; }
    }
}