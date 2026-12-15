using Microsoft.JSInterop;

namespace TheNerdCollective.MudComponents.Shared;

/// <summary>
/// Circuit-safe JS interop helpers (Blazor analyzer BL0016).
/// </summary>
public static class NerdJsInterop
{
    public static async ValueTask InvokeVoidAsync(IJSRuntime js, string identifier, params object?[] args)
    {
        try
        {
            await js.InvokeVoidAsync(identifier, args);
        }
        catch (JSDisconnectedException)
        {
        }
        catch (JSException)
        {
        }
    }

    public static async ValueTask<T?> InvokeAsync<T>(IJSRuntime js, string identifier, params object?[] args)
    {
        try
        {
            return await js.InvokeAsync<T>(identifier, args);
        }
        catch (JSDisconnectedException)
        {
            return default;
        }
        catch (JSException)
        {
            return default;
        }
    }
}