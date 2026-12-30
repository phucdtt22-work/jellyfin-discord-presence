using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;

namespace Jellyfin.Plugin.DiscordPresence.Web;

/// <summary>
/// Adds the plugin's menu script to Jellyfin's web page while it is being sent.
/// Jellyfin has no plugin API for its user menu. No file on disk is changed.
/// </summary>
/// <param name="isEnabled">Tells whether to add the script to this response.</param>
public sealed class MenuScriptFilter(Func<bool> isEnabled) : IStartupFilter
{
    // Relative to /web/, so it also works when the server has a base URL.
    private static readonly byte[] _tag = Encoding.UTF8.GetBytes(
        $"<script defer src=\"../DiscordPresence/menu.js?v={typeof(Plugin).Assembly.GetName().Version}\"></script>");

    /// <inheritdoc />
    public Action<IApplicationBuilder> Configure(Action<IApplicationBuilder> next) => app =>
    {
        app.Use(InvokeAsync);
        next(app);
    };

    /// <summary>Handles a request.</summary>
    /// <param name="context">Request.</param>
    /// <param name="next">The rest of the server.</param>
    /// <returns>A task.</returns>
    internal async Task InvokeAsync(HttpContext context, RequestDelegate next)
    {
        if (!HttpMethods.IsGet(context.Request.Method) || !IsWebPage(context.Request.Path) || !isEnabled())
        {
            await next(context).ConfigureAwait(false);
            return;
        }

        // Ask for the whole, uncompressed page. A cached copy may not have the script yet.
        var request = context.Request.Headers;
        request.Remove("Accept-Encoding");
        request.Remove("Range");
        request.Remove("If-Range");
        request.Remove("If-None-Match");
        request.Remove("If-Modified-Since");

        var response = context.Response;
        var original = response.Body;
        using var buffer = new MemoryStream();
        response.Body = buffer;
        try
        {
            await next(context).ConfigureAwait(false);
        }
        finally
        {
            response.Body = original;
        }

        var page = buffer.GetBuffer().AsMemory(0, (int)buffer.Length);
        var end = response.StatusCode == StatusCodes.Status200OK
            && response.ContentType?.StartsWith("text/html", StringComparison.OrdinalIgnoreCase) == true
            && response.Headers.ContentEncoding.Count == 0
                ? page.Span.LastIndexOf("</body>"u8)
                : -1;
        if (end < 0)
        {
            await original.WriteAsync(page, context.RequestAborted).ConfigureAwait(false);
            return;
        }

        // These describe the file on disk, not the page with the script.
        response.Headers.Remove("ETag");
        response.Headers.Remove("Last-Modified");
        response.Headers.Remove("Accept-Ranges");
        response.ContentLength = page.Length + _tag.Length;
        await original.WriteAsync(page[..end], context.RequestAborted).ConfigureAwait(false);
        await original.WriteAsync(_tag, context.RequestAborted).ConfigureAwait(false);
        await original.WriteAsync(page[end..], context.RequestAborted).ConfigureAwait(false);
    }

    private static bool IsWebPage(PathString path) =>
        path.Value is { } value
        && (value.EndsWith("/web/", StringComparison.OrdinalIgnoreCase)
            || value.EndsWith("/web/index.html", StringComparison.OrdinalIgnoreCase));
}
