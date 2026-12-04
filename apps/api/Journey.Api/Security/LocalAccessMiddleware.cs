using Journey.Api.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;

namespace Journey.Api.Security;

/// <summary>
/// Protects the loopback API from other local processes and web pages:
/// 1. Host header must be 127.0.0.1:&lt;port&gt; or localhost:&lt;port&gt; (DNS-rebinding defence).
/// 2. <c>?t=&lt;token&gt;</c> on any GET swaps the token for an HttpOnly, SameSite=Strict cookie and redirects.
/// 3. Every <c>/api/*</c> request needs the cookie (or the X-Journey-Token header, used by the shell).
/// In <c>--dev</c> mode (browser development through the Vite proxy) the token is not required and any
/// localhost port is accepted.
/// </summary>
public sealed class LocalAccessMiddleware(RequestDelegate next, LaunchToken token, SidecarOptions options, IServer server, ILogger<LocalAccessMiddleware> logger)
{
    private int? _boundPort;

    public async Task InvokeAsync(HttpContext context)
    {
        if (!IsAllowedHost(context.Request.Host))
        {
            context.Response.StatusCode = StatusCodes.Status400BadRequest;
            await context.Response.WriteAsync("Requests must be addressed to 127.0.0.1 or localhost.");
            return;
        }

        if (HttpMethods.IsGet(context.Request.Method) &&
            context.Request.Query.TryGetValue(LaunchToken.QueryName, out var t) &&
            token.Matches(t.ToString()))
        {
            context.Response.Cookies.Append(LaunchToken.CookieName, token.Value, new CookieOptions
            {
                HttpOnly = true,
                SameSite = SameSiteMode.Strict,
                Secure = false, // plain http on loopback
                Path = "/",
                IsEssential = true,
            });
            var query = QueryString.Create(context.Request.Query
                .Where(kv => kv.Key != LaunchToken.QueryName)
                .SelectMany(kv => kv.Value.Select(v => new KeyValuePair<string, string?>(kv.Key, v))));
            logger.LogInformation("Window connected with the launch token; cookie issued.");
            context.Response.Redirect(context.Request.PathBase + context.Request.Path + query);
            return;
        }

        if (context.Request.Path.StartsWithSegments("/api") && !options.Dev && !HasValidToken(context))
        {
            context.Response.StatusCode = StatusCodes.Status401Unauthorized;
            await context.Response.WriteAsJsonAsync(new
            {
                title = "This window isn't connected to the app.",
                detail = "Close this window and open the app again from its icon.",
            });
            return;
        }

        await next(context);
    }

    private bool HasValidToken(HttpContext context) =>
        token.Matches(context.Request.Cookies[LaunchToken.CookieName]) ||
        token.Matches(context.Request.Headers[LaunchToken.HeaderName].ToString());

    private bool IsAllowedHost(HostString host)
    {
        if (!host.HasValue)
        {
            return false;
        }

        var nameOk = string.Equals(host.Host, "127.0.0.1", StringComparison.Ordinal) ||
                     string.Equals(host.Host, "localhost", StringComparison.OrdinalIgnoreCase);
        if (!nameOk)
        {
            return false;
        }

        if (options.Dev)
        {
            return true;
        }

        var port = _boundPort ??= ResolveBoundPort();
        return host.Port == port;
    }

    private int? ResolveBoundPort()
    {
        var address = server.Features.Get<IServerAddressesFeature>()?.Addresses.FirstOrDefault();
        return address is null ? null : new Uri(address).Port;
    }
}
