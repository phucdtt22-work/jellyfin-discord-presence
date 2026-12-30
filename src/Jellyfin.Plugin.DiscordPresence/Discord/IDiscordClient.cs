namespace Jellyfin.Plugin.DiscordPresence.Discord;

/// <summary>Outcome of a Discord request.</summary>
public enum DiscordStatus
{
    /// <summary>The request succeeded.</summary>
    Ok,

    /// <summary>The access token is no longer valid.</summary>
    Unauthorized,

    /// <summary>The headless session token is unknown or expired.</summary>
    UnknownSession,

    /// <summary>Discord rejected the payload.</summary>
    Rejected,

    /// <summary>Too many requests.</summary>
    RateLimited,

    /// <summary>A network or server problem that may go away.</summary>
    Unavailable,
}

/// <summary>Outcome of sending an activity.</summary>
/// <param name="Status">Request status.</param>
/// <param name="SessionToken">Token used to update or delete the session.</param>
/// <param name="RetryAfter">Wait requested by Discord.</param>
public sealed record PresenceResult(DiscordStatus Status, string? SessionToken = null, TimeSpan? RetryAfter = null);

/// <summary>A code the user confirms on discord.com.</summary>
/// <param name="Secret">Secret used to poll for the token.</param>
/// <param name="UserCode">Code shown to the user.</param>
/// <param name="VerificationUrl">Page where the user confirms it.</param>
/// <param name="ExpiresIn">Lifetime.</param>
/// <param name="Interval">Polling interval.</param>
public sealed record DeviceCode(
    string Secret,
    string UserCode,
    string VerificationUrl,
    TimeSpan ExpiresIn,
    TimeSpan Interval);

/// <summary>An OAuth2 token pair.</summary>
/// <param name="AccessToken">Access token.</param>
/// <param name="RefreshToken">Refresh token.</param>
/// <param name="ExpiresAt">Expiry of the access token.</param>
public sealed record TokenPair(string AccessToken, string RefreshToken, DateTimeOffset ExpiresAt);

/// <summary>Outcome of a token request.</summary>
/// <param name="Tokens">Tokens on success.</param>
/// <param name="Error">OAuth2 error code, or "unavailable" for network problems.</param>
public sealed record TokenResult(TokenPair? Tokens, string? Error);

/// <summary>A Discord user.</summary>
/// <param name="Id">User ID.</param>
/// <param name="Name">Display name.</param>
public sealed record DiscordUser(string Id, string Name);

/// <summary>The few Discord endpoints the plugin needs.</summary>
public interface IDiscordClient
{
    /// <summary>Requests a code for the user to confirm.</summary>
    /// <param name="applicationId">Application ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The code, or null when Discord refused.</returns>
    Task<DeviceCode?> RequestDeviceCodeAsync(string applicationId, CancellationToken cancellationToken);

    /// <summary>Checks whether the user has confirmed the code.</summary>
    /// <param name="applicationId">Application ID.</param>
    /// <param name="deviceCode">Device code secret.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The tokens or an OAuth2 error.</returns>
    Task<TokenResult> RedeemDeviceCodeAsync(string applicationId, string deviceCode, CancellationToken cancellationToken);

    /// <summary>Exchanges a refresh token.</summary>
    /// <param name="applicationId">Application ID.</param>
    /// <param name="refreshToken">Refresh token.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The tokens or an OAuth2 error.</returns>
    Task<TokenResult> RefreshAsync(string applicationId, string refreshToken, CancellationToken cancellationToken);

    /// <summary>Revokes a token.</summary>
    /// <param name="applicationId">Application ID.</param>
    /// <param name="token">Token to revoke.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>A task.</returns>
    Task RevokeAsync(string applicationId, string token, CancellationToken cancellationToken);

    /// <summary>Gets the linked user.</summary>
    /// <param name="accessToken">Access token.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The user, or null on failure.</returns>
    Task<DiscordUser?> GetUserAsync(string accessToken, CancellationToken cancellationToken);

    /// <summary>Creates or updates the user's headless session.</summary>
    /// <param name="accessToken">Access token.</param>
    /// <param name="activity">Activity to show.</param>
    /// <param name="sessionToken">Existing session, or null to create one.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    Task<PresenceResult> SetActivityAsync(string accessToken, Activity activity, string? sessionToken, CancellationToken cancellationToken);

    /// <summary>Deletes a headless session, which removes the activity.</summary>
    /// <param name="accessToken">Access token.</param>
    /// <param name="sessionToken">Session token.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The outcome.</returns>
    Task<PresenceResult> ClearActivityAsync(string accessToken, string sessionToken, CancellationToken cancellationToken);
}
