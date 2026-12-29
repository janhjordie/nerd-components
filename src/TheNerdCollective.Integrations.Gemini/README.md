# TheNerdCollective.Integrations.Gemini

Generic .NET client for the Google **Generative Language API** (`generateContent`): text prompts, optional JSON mode, and inline images for vision tasks.

API keys are resolved by the **host application** via configuration or `IGeminiApiKeyStore` — this package never ships secrets.

## Installation

```bash
dotnet add package TheNerdCollective.Integrations.Gemini
```

## Quick start

```csharp
builder.Services.AddGeminiIntegration(builder.Configuration);
```

```json
{
  "Gemini": {
    "ApiKey": "",
    "DefaultModel": "gemini-2.5-flash",
    "FallbackModel": "gemini-flash-latest"
  }
}
```

Set `GEMINI_API_KEY` (or user secrets) in the host — leave `ApiKey` empty in committed config.

## Text + JSON

```csharp
GeminiGenerateResult result = await gemini.GenerateTextAsync(
    "Return {\"ok\":true} only",
    jsonResponse: true,
    cancellationToken);

if (result.Succeeded)
{
    string json = result.Text!;
}
```

## Vision

```csharp
byte[] jpeg = await File.ReadAllBytesAsync("receipt.jpg");
var result = await gemini.GenerateAsync(new GeminiGenerateRequest
{
    JsonResponse = true,
    Parts =
    [
        GeminiContentPart.InlineImage(jpeg, "image/jpeg"),
        GeminiContentPart.FromText("Extract merchant and total as JSON.")
    ]
});
```

## Usage telemetry

Implement `IGeminiCallObserver` and register it in DI to track tokens and success per call.