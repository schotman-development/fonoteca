using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;

namespace Fonoteca.Provider.Hosting;

/// <summary>
/// Refuses every request that does not carry the provider's bearer token,
/// except the liveness check.
/// </summary>
/// <remarks>
/// A provider holds a subscription, so an unauthenticated one would be a
/// download service for anyone who can reach its port. The token is compared in
/// constant time. A provider with no token configured does not start: a guard
/// that lets everything through when its secret is missing is worse than none,
/// because it looks like one.
/// </remarks>
public static class BearerGuard
{
    public static IApplicationBuilder UseBearerGuard(this IApplicationBuilder app, string token)
    {
        if (string.IsNullOrWhiteSpace(token))
        {
            throw new InvalidOperationException(
                "Provider:Token is not set. Give the provider the token Fonoteca will present, "
                + "as a systemd credential named Provider__Token.");
        }

        var expected = SHA256.HashData(Encoding.UTF8.GetBytes(token));

        return app.Use(async (context, next) =>
        {
            if (context.Request.Path == "/health")
            {
                await next(context).ConfigureAwait(false);
                return;
            }

            var header = context.Request.Headers.Authorization.ToString();
            var presented = header.StartsWith("Bearer ", StringComparison.OrdinalIgnoreCase) ? header[7..] : string.Empty;

            // Hashed first, so the comparison is of equal-length values and
            // leaks nothing about the length of the real one.
            if (!CryptographicOperations.FixedTimeEquals(SHA256.HashData(Encoding.UTF8.GetBytes(presented)), expected))
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return;
            }

            await next(context).ConfigureAwait(false);
        });
    }
}
