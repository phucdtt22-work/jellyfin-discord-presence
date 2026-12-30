using System.Text;
using Jellyfin.Plugin.DiscordPresence.Web;
using Microsoft.AspNetCore.Http;

namespace Jellyfin.Plugin.DiscordPresence.Tests;

public class MenuScriptTests
{
    private const string Page = "<html><body>Tiếng Việt</body></html>";

    [Theory]
    [InlineData("/web/")]
    [InlineData("/web/index.html")]
    [InlineData("/jellyfin/web/index.html")]
    public async Task Script_IsAddedToTheWebPage(string path)
    {
        var (response, body, request) = await Get(path);
        Assert.Matches("^<html><body>Tiếng Việt<script defer src=\"\\.\\./DiscordPresence/menu\\.js\\?v=[0-9.]+\"></script></body></html>$", body);
        Assert.Equal(Encoding.UTF8.GetByteCount(body), response.ContentLength);
        Assert.False(response.Headers.ContainsKey("ETag"));
        Assert.False(request.Headers.ContainsKey("If-None-Match"));
        Assert.False(request.Headers.ContainsKey("Accept-Encoding"));
    }

    [Theory]
    [InlineData("/web/main.js", "GET", true, "text/html", 200)]
    [InlineData("/Items", "GET", true, "text/html", 200)]
    [InlineData("/web/", "HEAD", true, "text/html", 200)]
    [InlineData("/web/", "GET", false, "text/html", 200)]
    [InlineData("/web/", "GET", true, "application/json", 200)]
    [InlineData("/web/", "GET", true, "text/html", 404)]
    public async Task OtherResponses_StayTheSame(string path, string method, bool enabled, string type, int status)
    {
        var (response, body, _) = await Get(path, method, enabled, type, status);
        Assert.Equal(Page, body);
        Assert.Equal(status, response.StatusCode);
        Assert.True(response.Headers.ContainsKey("ETag"));
    }

    private static async Task<(HttpResponse Response, string Body, HttpRequest Request)> Get(
        string path, string method = "GET", bool enabled = true, string type = "text/html", int status = 200)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = path;
        context.Request.Method = method;
        context.Request.Headers.IfNoneMatch = "\"old\"";
        context.Request.Headers.AcceptEncoding = "br";
        using var body = new MemoryStream();
        context.Response.Body = body;
        await new MenuScriptFilter(() => enabled).InvokeAsync(context, async c =>
        {
            c.Response.StatusCode = status;
            c.Response.ContentType = type;
            c.Response.Headers.ETag = "\"file\"";
            await c.Response.Body.WriteAsync(Encoding.UTF8.GetBytes(Page));
        });
        return (context.Response, Encoding.UTF8.GetString(body.ToArray()), context.Request);
    }
}
