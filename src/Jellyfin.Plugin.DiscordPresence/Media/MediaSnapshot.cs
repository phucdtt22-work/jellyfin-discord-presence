namespace Jellyfin.Plugin.DiscordPresence.Media;

/// <summary>Kinds of media that are presented differently.</summary>
public enum MediaKind
{
    /// <summary>Home videos, music videos and anything else.</summary>
    Other,

    /// <summary>A movie.</summary>
    Movie,

    /// <summary>A TV episode.</summary>
    Episode,

    /// <summary>A song or an audiobook.</summary>
    Music,

    /// <summary>A live TV or radio channel.</summary>
    LiveTv,
}

/// <summary>Everything about the current playback that can end up on the card.</summary>
public sealed record MediaSnapshot
{
    /// <summary>Gets the media kind.</summary>
    public MediaKind Kind { get; init; }

    /// <summary>Gets the item ID.</summary>
    public Guid ItemId { get; init; }

    /// <summary>Gets a value indicating whether only audio is played.</summary>
    public bool IsAudio { get; init; }

    /// <summary>Gets the title.</summary>
    public string Title { get; init; } = string.Empty;

    /// <summary>Gets the series name.</summary>
    public string? Series { get; init; }

    /// <summary>Gets the season number.</summary>
    public int? Season { get; init; }

    /// <summary>Gets the episode number.</summary>
    public int? Episode { get; init; }

    /// <summary>Gets the last episode number of a multi-episode file.</summary>
    public int? EpisodeEnd { get; init; }

    /// <summary>Gets the year.</summary>
    public int? Year { get; init; }

    /// <summary>Gets the genres.</summary>
    public IReadOnlyList<string> Genres { get; init; } = [];

    /// <summary>Gets the artists.</summary>
    public IReadOnlyList<string> Artists { get; init; } = [];

    /// <summary>Gets the album.</summary>
    public string? Album { get; init; }

    /// <summary>Gets the channel name.</summary>
    public string? Channel { get; init; }

    /// <summary>Gets the community rating, from 0 to 10.</summary>
    public float? Rating { get; init; }

    /// <summary>Gets the client name.</summary>
    public string Client { get; init; } = string.Empty;

    /// <summary>Gets the device name.</summary>
    public string Device { get; init; } = string.Empty;

    /// <summary>Gets the IMDb ID of the item itself.</summary>
    public string? ImdbId { get; init; }

    /// <summary>Gets the TMDB ID of the item itself.</summary>
    public string? TmdbId { get; init; }

    /// <summary>Gets the IMDb ID of the series.</summary>
    public string? SeriesImdbId { get; init; }

    /// <summary>Gets the TMDB ID of the series.</summary>
    public string? SeriesTmdbId { get; init; }

    /// <summary>Gets the MusicBrainz recording ID.</summary>
    public string? RecordingId { get; init; }

    /// <summary>Gets the MusicBrainz release ID.</summary>
    public string? ReleaseId { get; init; }

    /// <summary>Gets the MusicBrainz release group ID.</summary>
    public string? ReleaseGroupId { get; init; }

    /// <summary>Gets the IDs of the libraries that contain the item.</summary>
    public IReadOnlyList<Guid> Libraries { get; init; } = [];

    /// <summary>Gets the length, or null when unknown or live.</summary>
    public TimeSpan? Duration { get; init; }

    /// <summary>Gets the position at <see cref="CapturedAt"/>.</summary>
    public TimeSpan Position { get; init; }

    /// <summary>Gets a value indicating whether playback is paused.</summary>
    public bool IsPaused { get; init; }

    /// <summary>Gets the time the position was reported.</summary>
    public DateTimeOffset CapturedAt { get; init; }

    /// <summary>Gets the time playback was paused.</summary>
    public DateTimeOffset? PausedAt { get; init; }
}
