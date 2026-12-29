// Licensed under the Apache License, Version 2.0.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Polly;
using Polly.Extensions.Http;

namespace TheNerdCollective.Integrations.Gemini.Extensions;

/// <summary>
/// Registers the Gemini API client.
/// </summary>
public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Adds <see cref="GeminiService"/> from the "Gemini" configuration section.
    /// </summary>
  /// <remarks>
    /// Configure in the host app (user secrets or environment variables — never commit keys):
    /// <code>
    /// {
    ///   "Gemini": {
    ///     "ApiKey": "",
    ///     "DefaultModel": "gemini-2.5-flash"
    ///   }
    /// }
    /// </code>
    /// </remarks>
    public static IServiceCollection AddGeminiIntegration(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.Configure<GeminiOptions>(configuration.GetSection("Gemini"));
        services.AddSingleton<IGeminiApiKeyProvider>(sp => new GeminiApiKeyProvider(
            sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<GeminiOptions>>(),
            sp));
        services
            .AddHttpClient<GeminiService>()
            .AddPolicyHandler(GetRetryPolicy())
            .AddTypedClient((http, sp) => new GeminiService(
                http,
                sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<GeminiOptions>>(),
                sp.GetRequiredService<IGeminiApiKeyProvider>(),
                sp.GetService<IGeminiCallObserver>()));

        return services;
    }

    private static IAsyncPolicy<HttpResponseMessage> GetRetryPolicy() =>
        HttpPolicyExtensions
            .HandleTransientHttpError()
            .OrResult(response => response.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
            .WaitAndRetryAsync(
                retryCount: 3,
                sleepDurationProvider: retryAttempt => TimeSpan.FromSeconds(Math.Pow(2, retryAttempt)));
}