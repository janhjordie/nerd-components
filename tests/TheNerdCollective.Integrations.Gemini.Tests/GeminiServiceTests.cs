using System.Net;
using System.Text.Json;
using Microsoft.Extensions.Options;
using TheNerdCollective.Integrations.Gemini;
using Xunit;

namespace TheNerdCollective.Integrations.Gemini.Tests;

public sealed class GeminiServiceTests
{
    [Fact]
    public async Task GenerateTextAsync_posts_generateContent_with_json_mode()
    {
        string? requestBody = null;
        var handler = new StubHttpMessageHandler(async (request, cancellationToken) =>
        {
            Assert.Equal(HttpMethod.Post, request.Method);
            Assert.Contains("/v1beta/models/test-model:generateContent", request.RequestUri?.AbsolutePath);
            Assert.Equal("secret-key", request.Headers.GetValues("x-goog-api-key").Single());
            requestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return JsonResponse(
                """
                {
                  "candidates":[{"content":{"parts":[{"text":"{\"merchant\":\"Netto\"}"}]}}],
                  "usageMetadata":{"totalTokenCount":42}
                }
                """);
        });
        GeminiService service = CreateService(handler);

        GeminiGenerateResult result = await service.GenerateAsync(new GeminiGenerateRequest
        {
            Model = "test-model",
            JsonResponse = true,
            UseFallbackModel = false,
            Parts = [GeminiContentPart.FromText("Read the receipt.")]
        });

        Assert.True(result.Succeeded);
        Assert.Equal("{\"merchant\":\"Netto\"}", result.Text);
        Assert.Equal(42, result.TotalTokenCount);

        using JsonDocument body = JsonDocument.Parse(requestBody!);
        Assert.Equal("application/json", body.RootElement.GetProperty("generationConfig").GetProperty("responseMimeType").GetString());
        Assert.Equal("Read the receipt.", body.RootElement.GetProperty("contents")[0].GetProperty("parts")[0].GetProperty("text").GetString());
    }

    [Fact]
    public async Task GenerateAsync_includes_inline_image_as_base64()
    {
        string? requestBody = null;
        var handler = new StubHttpMessageHandler(async (request, cancellationToken) =>
        {
            requestBody = await request.Content!.ReadAsStringAsync(cancellationToken);
            return JsonResponse("""{"candidates":[{"content":{"parts":[{"text":"ok"}]}}]}""");
        });
        GeminiService service = CreateService(handler);
        byte[] bytes = [0x01, 0x02, 0x03];

        GeminiGenerateResult result = await service.GenerateAsync(new GeminiGenerateRequest
        {
            Model = "vision",
            UseFallbackModel = false,
            Parts =
            [
                GeminiContentPart.InlineImage(bytes, "image/jpeg"),
                GeminiContentPart.FromText("prompt")
            ]
        });

        Assert.True(result.Succeeded);
        using JsonDocument body = JsonDocument.Parse(requestBody!);
        var imagePart = body.RootElement.GetProperty("contents")[0].GetProperty("parts")[0];
        Assert.Equal("image/jpeg", imagePart.GetProperty("inlineData").GetProperty("mimeType").GetString());
        Assert.Equal(Convert.ToBase64String(bytes), imagePart.GetProperty("inlineData").GetProperty("data").GetString());
    }

    private static GeminiService CreateService(HttpMessageHandler handler)
    {
        var client = new HttpClient(handler) { BaseAddress = new Uri("https://generativelanguage.googleapis.com/") };
        var options = Options.Create(new GeminiOptions
        {
            ApiKey = "secret-key",
            DefaultModel = "test-model"
        });
        return new GeminiService(client, options);
    }

    private static HttpResponseMessage JsonResponse(string json, HttpStatusCode statusCode = HttpStatusCode.OK) =>
        new(statusCode) { Content = new StringContent(json, System.Text.Encoding.UTF8, "application/json") };

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            handler(request, cancellationToken);
    }
}