namespace Jellyfin.Plugin.DiscordPresence.Configuration;

/// <summary>Which line Discord shows under the user's name in the member list.</summary>
public enum StatusLine
{
    /// <summary>The activity name, for example "Jellyfin".</summary>
    ActivityName = 0,

    /// <summary>The second line of the card.</summary>
    State = 1,

    /// <summary>The first line of the card, normally the title.</summary>
    Details = 2,
}

/// <summary>Service that music links point to.</summary>
public enum MusicLinkService
{
    /// <summary>MusicBrainz, only when the file is tagged.</summary>
    MusicBrainz,

    /// <summary>Spotify search.</summary>
    Spotify,

    /// <summary>YouTube Music search.</summary>
    YouTubeMusic,
}

/// <summary>A pair of templates for the two text lines of the card.</summary>
/// <param name="Details">First line.</param>
/// <param name="State">Second line.</param>
public sealed record LineTemplates(string Details, string State);

/// <summary>Preferences that every linked user controls for themselves.</summary>
public sealed record UserSettings
{
    /// <summary>Longest template accepted from a user.</summary>
    public const int MaxTemplateLength = 256;

    /// <summary>Gets a value indicating whether anything is shared at all.</summary>
    public bool Enabled { get; init; } = true;

    /// <summary>Gets a value indicating whether movies are shared.</summary>
    public bool ShareMovies { get; init; } = true;

    /// <summary>Gets a value indicating whether episodes are shared.</summary>
    public bool ShareEpisodes { get; init; } = true;

    /// <summary>Gets a value indicating whether music and audiobooks are shared.</summary>
    public bool ShareMusic { get; init; } = true;

    /// <summary>Gets a value indicating whether live TV is shared.</summary>
    public bool ShareLiveTv { get; init; } = true;

    /// <summary>Gets a value indicating whether home videos, music videos and other video is shared.</summary>
    public bool ShareOther { get; init; }

    /// <summary>Gets the libraries that are never shared.</summary>
    public IReadOnlyList<Guid> ExcludedLibraries { get; init; } = [];

    /// <summary>Gets client names (or parts of them) that are ignored, separated by commas.</summary>
    public string IgnoredClients { get; init; } = string.Empty;

    /// <summary>Gets a value indicating whether the card stays up while playback is paused.</summary>
    public bool ShowPaused { get; init; } = true;

    /// <summary>Gets the minutes after which a paused card is removed. Zero keeps it.</summary>
    public int ClearPausedAfterMinutes { get; init; } = 15;

    /// <summary>Gets a value indicating whether the progress bar is shown.</summary>
    public bool ShowProgress { get; init; } = true;

    /// <summary>Gets a value indicating whether posters and covers are shown.</summary>
    public bool ShowArtwork { get; init; } = true;

    /// <summary>Gets a value indicating whether titles link to IMDb, TMDB or a music service.</summary>
    public bool ShowLinks { get; init; } = true;

    /// <summary>Gets a value indicating whether buttons are shown below the card.</summary>
    public bool ShowButtons { get; init; } = true;

    /// <summary>Gets the member list line.</summary>
    public StatusLine StatusLine { get; init; } = StatusLine.Details;

    /// <summary>Gets the service music links point to.</summary>
    public MusicLinkService MusicLinks { get; init; } = MusicLinkService.MusicBrainz;

    /// <summary>Gets the movie templates.</summary>
    public LineTemplates Movie { get; init; } = new("{title}[ ({year})]", "{genres}");

    /// <summary>Gets the episode templates.</summary>
    public LineTemplates Episode { get; init; } = new("{series}", "[{episode} · ]{title}");

    /// <summary>Gets the music templates.</summary>
    public LineTemplates Music { get; init; } = new("{title}", "{artists}");

    /// <summary>Gets the live TV templates.</summary>
    public LineTemplates LiveTv { get; init; } = new("{title}", "{channel}");

    /// <summary>Gets the templates for everything else.</summary>
    public LineTemplates Other { get; init; } = new("{title}", "{artists}");

    /// <summary>Returns a copy with missing or oversized values replaced, for input from the web page.</summary>
    /// <returns>Safe settings.</returns>
    public UserSettings Normalize()
    {
        var defaults = new UserSettings();
        return this with
        {
            ExcludedLibraries = ExcludedLibraries ?? [],
            IgnoredClients = Limit(IgnoredClients, 512),
            ClearPausedAfterMinutes = Math.Clamp(ClearPausedAfterMinutes, 0, 1440),
            StatusLine = Enum.IsDefined(StatusLine) ? StatusLine : defaults.StatusLine,
            MusicLinks = Enum.IsDefined(MusicLinks) ? MusicLinks : defaults.MusicLinks,
            Movie = Clean(Movie, defaults.Movie),
            Episode = Clean(Episode, defaults.Episode),
            Music = Clean(Music, defaults.Music),
            LiveTv = Clean(LiveTv, defaults.LiveTv),
            Other = Clean(Other, defaults.Other),
        };
    }

    private static LineTemplates Clean(LineTemplates? value, LineTemplates fallback) =>
        value is null || string.IsNullOrWhiteSpace(value.Details)
            ? fallback
            : new LineTemplates(Limit(value.Details, MaxTemplateLength), Limit(value.State, MaxTemplateLength));

    private static string Limit(string? value, int max) =>
        value is null ? string.Empty : value.Length <= max ? value : value[..max];
}
