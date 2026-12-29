// Licensed under the Apache License, Version 2.0.

using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Polly;
using Polly.Extensions.Http;

namespace TheNerdCollective.Integrations.Cursor.Extensions;

public static class ServiceCollectionExtensions
{
    /// <summary>
    /// Adds <see cref="CursorAgentsService"/> from the "Cursor" configuration section.
    /// </summary>
    public static IServiceCollection AddCursorIntegration(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services.Configure<CursorOptions>(configuration.GetSection("Cursor"));
        services.AddSingleton<ICursorApiKeyProvider>(sp => new CursorApiKeyProvider(
            sp.GetRequiredService<Microsoft.Extensions.Options.IOptions<CursorOptions>>(),
            sp));
        services
            .AddHttpClient<CursorAgentsService>()
            .AddPolicyHandler(GetRetryPolicy());

        return services;
    }

    private static IAsyncPolicy<HttpResponseMessage> GetRetryPolicy()
    {
        return HttpPolicyExtensions
            .HandleTransientHttpError()
            .OrResult(response => response.StatusCode == System.Net.HttpStatusCode.TooManyRequests)
            .WaitAndRetryAsync(
                retryCount: 3,
                sleepDurationProvider: retryAttempt => TimeSpan.FromSeconds(Math.Pow(2, retryAttempt)));
    }
}