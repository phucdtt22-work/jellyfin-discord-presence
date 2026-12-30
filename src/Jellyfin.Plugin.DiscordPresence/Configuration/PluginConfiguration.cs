using MediaBrowser.Model.Plugins;

namespace Jellyfin.Plugin.DiscordPresence.Configuration;

/// <summary>Where Discord loads posters and covers from.</summary>
public enum ArtworkSource
{
    /// <summary>Public metadata services (TMDB, Cover Art Archive, ...). Never reveals the server address.</summary>
    Public,

    /// <summary>This server. Requires a public URL, which becomes visible to anyone who inspects the image.</summary>
    Server,

    /// <summary>No posters, only the Jellyfin logo.</summary>
    None,
}

/// <summary>
/// Server-wide settings. Account tokens are deliberately not stored here, because the server
/// returns this object through its configuration API.
/// </summary>
public class PluginConfiguration : BasePluginConfiguration
{
    /// <summary>Gets or sets the ID of the administrator's own Discord application. Nobody can connect without it.</summary>
    public string ApplicationId { get; set; } = string.Empty;

    /// <summary>Gets or sets the name shown after "Watching" or "Listening to".</summary>
    public string ActivityName { get; set; } = "Jellyfin";

    /// <summary>Gets or sets the artwork source.</summary>
    public ArtworkSource ArtworkSource { get; set; } = ArtworkSource.Public;

    /// <summary>Gets or sets the public server URL, used only with <see cref="ArtworkSource.Server"/>.</summary>
    public string PublicServerUrl { get; set; } = string.Empty;

    /// <summary>Gets or sets a value indicating whether Jellyfin's user menu links to the personal page.</summary>
    public bool ShowMenuLink { get; set; } = true;

    /// <summary>Gets the application ID to use for new links.</summary>
    /// <returns>The ID, or null until the administrator has entered a valid one.</returns>
    public string? GetApplicationId()
    {
        var id = ApplicationId?.Trim() ?? string.Empty;
        return id.Length is >= 17 and <= 20 && id.All(char.IsAsciiDigit) ? id : null;
    }
}
