# TheNerdCollective.Integrations.Cursor

.NET client for the **Cursor Cloud Agents API** (`https://api.cursor.com/v1/agents`): one-shot prompts with optional images, defaulting to **Composer 2.5**.

Use this when you already bill through Cursor (e.g. Composer at ~$0.50/M input, $2.50/M output on standard Composer 2.5). For lightweight vision JSON on receipts, `TheNerdCollective.Integrations.Gemini` is usually faster and cheaper; this package is for teams standardized on Cursor.

API keys are resolved by the **host application** — never commit keys to this public repo.

## Installation

```bash
dotnet add package TheNerdCollective.Integrations.Cursor
```

## Configuration

```json
{
  "Cursor": {
    "ApiKey": "",
    "DefaultModel": "composer-2.5",
    "ArchiveAgentAfterPrompt": true
  }
}
```

Set `CURSOR_API_KEY` in the host (Dashboard → Integrations, or a team service account).

```csharp
builder.Services.AddCursorIntegration(builder.Configuration);
```

## One-shot prompt

```csharp
CursorPromptResult result = await cursor.PromptAsync(new CursorPromptRequest
{
    Text = "Reply with JSON only: {\"ok\":true}",
    Mode = "plan"
});

if (result.Succeeded)
{
    string text = result.Text!;
}
```

## Vision (up to 5 images)

```csharp
byte[] jpeg = await File.ReadAllBytesAsync("receipt.jpg");
var result = await cursor.PromptAsync(new CursorPromptRequest
{
    Text = "Extract merchant and total as JSON.",
    Images = [CursorPromptImage.FromBytes(jpeg, "image/jpeg")]
});
```

## Models

```csharp
IReadOnlyList<CursorModelInfo> models = await cursor.ListModelsAsync();
```

## Notes

- Each prompt creates a **no-repo cloud agent**, polls the first run, then **archives** the agent (configurable).
- Auth: HTTP Basic with `apiKey:` (per Cursor API docs).
- Full agent tooling (MCP, repos, PRs) is available via the REST API; extend this client or use `@cursor/sdk` / `cursor-sdk` for advanced flows.

See [Cloud Agents API](https://cursor.com/docs/cloud-agent/api/endpoints) and [Cursor SDK](https://cursor.com/docs/sdk/typescript).