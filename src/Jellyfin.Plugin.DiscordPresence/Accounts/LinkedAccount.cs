using Jellyfin.Plugin.DiscordPresence.Configuration;
using Jellyfin.Plugin.DiscordPresence.Discord;

namespace Jellyfin.Plugin.DiscordPresence.Accounts;

/// <summary>A Jellyfin user's settings and, once linked, their Discord account.</summary>
public sealed record LinkedAccount
{
    /// <summary>Gets the Jellyfin user ID.</summary>
    public required Guid UserId { get; init; }

    /// <summary>Gets the user's settings.</summary>
    public UserSettings Settings { get; init; } = new();

    /// <summary>Gets the application the tokens belong to.</summary>
    public string ApplicationId { get; init; } = string.Empty;

    /// <summary>Gets the Discord user.</summary>
    public DiscordUser? Discord { get; init; }

    /// <summary>Gets the tokens, or null when not linked or when Discord access was revoked.</summary>
    public TokenPair? Tokens { get; init; }
}
