using System.Net;
using System.Text;
using Microsoft.Extensions.Options;
using TheNerdCollective.Integrations.Cursor;
using Xunit;

namespace TheNerdCollective.Integrations.Cursor.Tests;

public sealed class CursorAgentsServiceTests
{
    [Fact]
    public async Task PromptAsync_creates_agent_polls_run_and_archives()
    {
        int getRunCount = 0;
        var handler = new StubHttpMessageHandler(async (request, cancellationToken) =>
        {
            string path = request.RequestUri?.AbsolutePath ?? "";
            Assert.StartsWith("Basic ", request.Headers.Authorization?.ToString());

            if (request.Method == HttpMethod.Post && path.EndsWith("/v1/agents", StringComparison.Ordinal))
            {
                string body = await request.Content!.ReadAsStringAsync(cancellationToken);
                Assert.Contains("Extract JSON", body);
                Assert.Contains("composer-2.5", body);
                return Json("""{"agent":{"id":"bc-1","latestRunId":"run-1"},"run":{"id":"run-1","agentId":"bc-1","status":"RUNNING"}}""");
            }

            if (request.Method == HttpMethod.Get && path.Contains("/runs/run-1"))
            {
                getRunCount++;
                if (getRunCount < 2)
                {
                    return Json("""{"id":"run-1","agentId":"bc-1","status":"RUNNING"}""");
                }

                return Json("""{"id":"run-1","agentId":"bc-1","status":"FINISHED","result":"{\"merchant\":\"Netto\"}","durationMs":1200}""");
            }

            if (request.Method == HttpMethod.Post && path.EndsWith("/archive", StringComparison.Ordinal))
            {
                return new HttpResponseMessage(HttpStatusCode.OK);
            }

            return new HttpResponseMessage(HttpStatusCode.NotFound);
        });

        CursorAgentsService service = CreateService(handler, archive: true);

        CursorPromptResult result = await service.PromptAsync(new CursorPromptRequest
        {
            Text = "Extract JSON"
        });

        Assert.True(result.Succeeded);
        Assert.Equal("{\"merchant\":\"Netto\"}", result.Text);
        Assert.Equal("bc-1", result.AgentId);
        Assert.Equal("run-1", result.RunId);
        Assert.Equal(1200, result.DurationMs);
        Assert.True(getRunCount >= 2);
    }

    private static CursorAgentsService CreateService(HttpMessageHandler handler, bool archive)
    {
        var client = new HttpClient(handler) { BaseAddress = new Uri("https://api.cursor.com/") };
        var options = Options.Create(new CursorOptions
        {
            ApiKey = "cursor_test_key",
            DefaultModel = "composer-2.5",
            PollIntervalMilliseconds = 1,
            MaxWaitSeconds = 5,
            ArchiveAgentAfterPrompt = archive
        });
        return new CursorAgentsService(client, options);
    }

    private static HttpResponseMessage Json(string json) =>
        new(HttpStatusCode.OK)
        {
            Content = new StringContent(json, Encoding.UTF8, "application/json")
        };

    private sealed class StubHttpMessageHandler(
        Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken) =>
            handler(request, cancellationToken);
    }
}