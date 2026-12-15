using Microsoft.JSInterop;

namespace TheNerdCollective.MudComponents.Shared;

/// <summary>
/// Downloads generated text as a file through <c>nerd-shared.js</c>.
/// </summary>
public sealed class NerdDownloadService(IJSRuntime jsRuntime)
{
    /// <summary>Triggers a browser download for the provided file name and text content.</summary>
    public ValueTask DownloadTextAsync(string fileName, string content) =>
        NerdJsInterop.InvokeVoidAsync(jsRuntime, "nerdShared.downloadText", fileName, content);

    /// <summary>Triggers a browser download for binary content.</summary>
    public ValueTask DownloadBytesAsync(string fileName, byte[] content, string contentType) =>
        NerdJsInterop.InvokeVoidAsync(
            jsRuntime,
            "nerdShared.downloadBytes",
            fileName,
            Convert.ToBase64String(content),
            contentType);
}
