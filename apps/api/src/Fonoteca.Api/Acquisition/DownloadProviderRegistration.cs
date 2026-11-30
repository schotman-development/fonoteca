using Microsoft.Extensions.Http.Resilience;
using System.Net.Http.Headers;
using Fonoteca.Api.Configuration;

namespace Fonoteca.Api.Acquisition;

public static class DownloadProviderRegistration
{
    /// <summary>
    /// A pair of HTTP clients per configured provider, and the registry over them.
    /// </summary>
    /// <remarks>
    /// <b>Two clients because a track is not a JSON answer.</b> The first has the
    /// standard resilience pipeline with retries off for unsafe methods —
    /// retrying <c>POST /v1/downloads</c> would start the same album twice. The
    /// second has none and no overall timeout: an album's bytes take as long as
    /// they take, and the only stall detection that matters is the connection
    /// itself.
    /// </remarks>
    public static IServiceCollection AddDownloadProviders(this IServiceCollection services, AcquisitionSettings settings)
    {
        foreach (var (key, provider) in settings.Providers)
        {
            if (string.IsNullOrWhiteSpace(provider.Url)) continue;

            var id = DownloadProviders.Normalise(key);

            void Configure(HttpClient client)
            {
                client.BaseAddress = new Uri(provider.Url.TrimEnd('/') + "/", UriKind.Absolute);

                if (!string.IsNullOrWhiteSpace(provider.Token))
                {
                    client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", provider.Token);
                }
            }

            services.AddHttpClient(DownloadProviders.ClientName(id), Configure)
                .AddStandardResilienceHandler(resilience =>
                {
                    resilience.Retry.DisableForUnsafeHttpMethods();
                    resilience.AttemptTimeout.Timeout = TimeSpan.FromSeconds(60);
                    resilience.CircuitBreaker.SamplingDuration = TimeSpan.FromSeconds(120);
                    resilience.TotalRequestTimeout.Timeout = TimeSpan.FromSeconds(180);
                });

            services.AddHttpClient(DownloadProviders.BytesClientName(id), client =>
            {
                Configure(client);
                client.Timeout = Timeout.InfiniteTimeSpan;
            });
        }

        services.AddSingleton<DownloadProviders>();

        return services;
    }
}
