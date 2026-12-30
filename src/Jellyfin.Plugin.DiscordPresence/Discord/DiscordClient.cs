using System.Globalization;
using System.Net;
using System.Net.Http.Headers;
using System.Net.Http.Json;
using System.Text.Json;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.DiscordPresence.Discord;

/// <summary>Talks to Discord over HTTPS. Tokens and response bodies with tokens are never logged.</summary>
public sealed class DiscordClient : IDiscordClient
{
    /// <summary>Scopes of the Social SDK's presence features. Discord offers nothing narrower.</summary>
    internal const string Scopes = "openid sdk.social_layer_presence";

    private const string Api = "https://discord.com/api/v10/";
    private const string Sessions = Api + "users/@me/headless-sessions";
    private const int UnknownSessionCode = 50014;

    private static readonly string _userAgent =
        $"DiscordBot ({Plugin.ProjectUrl}, {typeof(DiscordClient).Assembly.GetName().Version})";

    private readonly IHttpClientFactory _http;
    private readonly ILogger<DiscordClient> _logger;

    /// <summary>Initializes a new instance of the <see cref="DiscordClient"/> class.</summary>
    /// <param name="http">HTTP client factory.</param>
    /// <param name="logger">Logger.</param>
    public DiscordClient(IHttpClientFactory http, ILogger<DiscordClient> logger)
    {
        _http = http;
        _logger = logger;
    }

    /// <inheritdoc />
    public async Task<DeviceCode?> RequestDeviceCodeAsync(string applicationId, CancellationToken cancellationToken)
    {
        var (status, body, _) = await SendAsync(
            HttpMethod.Post,
            Api + "oauth2/device/authorize",
            Form(("client_id", applicationId), ("scope", Scopes)),
            null,
            cancellationToken).ConfigureAwait(false);

        if (status != HttpStatusCode.OK || Text(body, "device_code") is not { } secret || Text(body, "user_code") is not { } code)
        {
            _logger.LogWarning("Discord refused a device code: HTTP {Status} {Error}", (int?)status, Text(body, "error"));
            return null;
        }

        return new DeviceCode(
            secret,
            code,
            Text(body, "verification_uri_complete") ?? Text(body, "verification_uri") ?? "https://discord.com/activate",
            TimeSpan.FromSeconds(Number(body, "expires_in") ?? 300),
            TimeSpan.FromSeconds(Number(body, "interval") ?? 5));
    }

    /// <inheritdoc />
    public Task<TokenResult> RedeemDeviceCodeAsync(string applicationId, string deviceCode, CancellationToken cancellationToken) =>
        RequestTokenAsync(
            Form(
                ("client_id", applicationId),
                ("grant_type", "urn:ietf:params:oauth:grant-type:device_code"),
                ("device_code", deviceCode)),
            null,
            cancellationToken);

    /// <inheritdoc />
    public Task<TokenResult> RefreshAsync(string applicationId, string refreshToken, CancellationToken cancellationToken) =>
        RequestTokenAsync(
            Form(("client_id", applicationId), ("grant_type", "refresh_token"), ("refresh_token", refreshToken)),
            refreshToken,
            cancellationToken);

    /// <inheritdoc />
    public async Task RevokeAsync(string applicationId, string token, CancellationToken cancellationToken) =>
        await SendAsync(
            HttpMethod.Post,
            Api + "oauth2/token/revoke",
            Form(("client_id", applicationId), ("token", token)),
            null,
            cancellationToken).ConfigureAwait(false);

    /// <inheritdoc />
    public async Task<DiscordUser?> GetUserAsync(string accessToken, CancellationToken cancellationToken)
    {
        var (status, body, _) = await SendAsync(HttpMethod.Get, Api + "users/@me", null, accessToken, cancellationToken)
            .ConfigureAwait(false);
        return status == HttpStatusCode.OK && Text(body, "id") is { } id
            ? new DiscordUser(id, Text(body, "global_name") ?? Text(body, "username") ?? id)
            : null;
    }

    /// <inheritdoc />
    public async Task<PresenceResult> SetActivityAsync(
        string accessToken,
        Activity activity,
        string? sessionToken,
        CancellationToken cancellationToken)
    {
        var payload = JsonContent.Create(
            new Dictionary<string, object?> { ["activities"] = new[] { activity }, ["token"] = sessionToken }
                .Where(p => p.Value is not null)
                .ToDictionary(p => p.Key, p => p.Value),
            options: Activity.JsonOptions);
        var (status, body, retryAfter) = await SendAsync(HttpMethod.Post, Sessions, payload, accessToken, cancellationToken)
            .ConfigureAwait(false);
        return new PresenceResult(Classify(status, body), Text(body, "token") ?? sessionToken, retryAfter);
    }

    /// <inheritdoc />
    public async Task<PresenceResult> ClearActivityAsync(string accessToken, string sessionToken, CancellationToken cancellationToken)
    {
        var (status, body, retryAfter) = await SendAsync(
            HttpMethod.Post,
            Sessions + "/delete",
            JsonContent.Create(new { token = sessionToken }),
            accessToken,
            cancellationToken).ConfigureAwait(false);
        return new PresenceResult(Classify(status, body), null, retryAfter);
    }

    private static FormUrlEncodedContent Form(params (string Key, string Value)[] fields) =>
        new(fields.Select(f => KeyValuePair.Create(f.Key, f.Value)));

    private static string? Text(JsonElement? body, string name) =>
        body is { ValueKind: JsonValueKind.Object } b && b.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String
            ? v.GetString()
            : null;

    private static double? Number(JsonElement? body, string name) =>
        body is { ValueKind: JsonValueKind.Object } b && b.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.Number
            ? v.GetDouble()
            : null;

    private async Task<TokenResult> RequestTokenAsync(HttpContent form, string? previousRefreshToken, CancellationToken cancellationToken)
    {
        var (status, body, _) = await SendAsync(HttpMethod.Post, Api + "oauth2/token", form, null, cancellationToken)
            .ConfigureAwait(false);
        if (status == HttpStatusCode.OK && Text(body, "access_token") is { } access)
        {
            var lifetime = TimeSpan.FromSeconds(Number(body, "expires_in") ?? 604_800);
            return new TokenResult(
                new TokenPair(
                    access,
                    Text(body, "refresh_token") ?? previousRefreshToken ?? string.Empty,
                    DateTimeOffset.UtcNow + lifetime),
                null);
        }

        // Only OAuth2 errors from a 4xx answer are final. Everything else is worth another try.
        var error = status is >= HttpStatusCode.BadRequest and < HttpStatusCode.InternalServerError and not HttpStatusCode.TooManyRequests
            ? Text(body, "error")
            : null;
        return new TokenResult(null, error ?? "unavailable");
    }

    private DiscordStatus Classify(HttpStatusCode? status, JsonElement? body)
    {
        switch (status)
        {
            case HttpStatusCode.OK or HttpStatusCode.NoContent:
                return DiscordStatus.Ok;
            case HttpStatusCode.Unauthorized:
                return DiscordStatus.Unauthorized;
            case HttpStatusCode.TooManyRequests:
                return DiscordStatus.RateLimited;
            case HttpStatusCode.BadRequest when Number(body, "code") == UnknownSessionCode:
                return DiscordStatus.UnknownSession;
            case null or >= HttpStatusCode.InternalServerError:
                return DiscordStatus.Unavailable;
            default:
                _logger.LogWarning("Discord rejected a presence request: HTTP {Status} {Body}", (int)status, body?.GetRawText());
                return DiscordStatus.Rejected;
        }
    }

    private async Task<(HttpStatusCode? Status, JsonElement? Body, TimeSpan? RetryAfter)> SendAsync(
        HttpMethod method,
        string url,
        HttpContent? content,
        string? accessToken,
        CancellationToken cancellationToken)
    {
        using var request = new HttpRequestMessage(method, url) { Content = content };
        request.Headers.TryAddWithoutValidation("User-Agent", _userAgent);
        if (accessToken is not null)
        {
            request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", accessToken);
        }

        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(TimeSpan.FromSeconds(15));
        try
        {
            using var response = await _http.CreateClient().SendAsync(request, timeout.Token).ConfigureAwait(false);
            var raw = await response.Content.ReadAsByteArrayAsync(timeout.Token).ConfigureAwait(false);
            JsonElement? body = null;
            try
            {
                body = raw.Length == 0 ? null : JsonSerializer.Deserialize<JsonElement>(raw);
            }
            catch (JsonException)
            {
                // Proxies answer with HTML now and then. The status code is enough.
            }

            TimeSpan? retryAfter = null;
            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                var header = response.Headers.TryGetValues("Retry-After", out var values) ? values.FirstOrDefault() : null;
                var seconds = Number(body, "retry_after")
                    ?? (double.TryParse(header, NumberStyles.Float, CultureInfo.InvariantCulture, out var s) ? s : 20);
                retryAfter = TimeSpan.FromSeconds(Math.Clamp(seconds, 1, 3600));
            }

            return (response.StatusCode, body, retryAfter);
        }
        catch (Exception ex) when (ex is HttpRequestException or IOException
            || (ex is OperationCanceledException && !cancellationToken.IsCancellationRequested))
        {
            _logger.LogDebug(ex, "Discord could not be reached");
            return (null, null, null);
        }
    }
}
