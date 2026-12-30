using System.Globalization;
using Jellyfin.Plugin.DiscordPresence.Configuration;
using Jellyfin.Plugin.DiscordPresence.Discord;
using Jellyfin.Plugin.DiscordPresence.Media;

namespace Jellyfin.Plugin.DiscordPresence.Presence;

/// <summary>Public pages about the current media.</summary>
/// <param name="Title">Link of the first line and the poster.</param>
/// <param name="Subtitle">Link of the second line.</param>
/// <param name="Buttons">Buttons, most useful first.</param>
internal sealed record MediaLinks(string? Title, string? Subtitle, IReadOnlyList<ActivityButton> Buttons)
{
    private static readonly MediaLinks _none = new(null, null, []);

    /// <summary>Finds the links for a playback.</summary>
    /// <param name="media">Playback.</param>
    /// <param name="music">Service for music links.</param>
    /// <returns>The links.</returns>
    public static MediaLinks For(MediaSnapshot media, MusicLinkService music) => media.Kind switch
    {
        MediaKind.Movie => ForVideo(Imdb(media.ImdbId), Tmdb("movie", media.TmdbId), null),
        MediaKind.Episode => ForVideo(
            Imdb(media.SeriesImdbId),
            Tmdb("tv", media.SeriesTmdbId),
            Imdb(media.ImdbId) ?? TmdbEpisode(media)),
        MediaKind.Music => ForMusic(media, music),
        _ => _none,
    };

    private static MediaLinks ForVideo(string? imdb, string? tmdb, string? subtitle)
    {
        var buttons = new List<ActivityButton>(2);
        if (imdb is not null)
        {
            buttons.Add(new ActivityButton("View on IMDb", imdb));
        }

        if (tmdb is not null)
        {
            buttons.Add(new ActivityButton("View on TMDB", tmdb));
        }

        return new MediaLinks(imdb ?? tmdb, subtitle, buttons);
    }

    private static MediaLinks ForMusic(MediaSnapshot media, MusicLinkService service)
    {
        var query = Uri.EscapeDataString(string.Join(' ', media.Artists.Take(1).Append(media.Title)));
        var (url, label) = service switch
        {
            MusicLinkService.Spotify => ("https://open.spotify.com/search/" + query, "Find on Spotify"),
            MusicLinkService.YouTubeMusic => ("https://music.youtube.com/search?q=" + query, "Find on YouTube Music"),
            _ => (MusicBrainz(media), "View on MusicBrainz"),
        };
        return url is null ? _none : new MediaLinks(url, null, [new ActivityButton(label, url)]);
    }

    private static string? MusicBrainz(MediaSnapshot media) =>
        Guid.TryParse(media.RecordingId, out var recording) ? $"https://musicbrainz.org/recording/{recording}"
        : Guid.TryParse(media.ReleaseId, out var release) ? $"https://musicbrainz.org/release/{release}"
        : null;

    private static string? Imdb(string? id) =>
        id is { Length: > 2 } && id.StartsWith("tt", StringComparison.Ordinal) && id.AsSpan(2).IndexOfAnyExceptInRange('0', '9') < 0
            ? $"https://www.imdb.com/title/{id}/"
            : null;

    private static string? Tmdb(string type, string? id) =>
        int.TryParse(id, NumberStyles.None, CultureInfo.InvariantCulture, out var n)
            ? string.Create(CultureInfo.InvariantCulture, $"https://www.themoviedb.org/{type}/{n}")
            : null;

    private static string? TmdbEpisode(MediaSnapshot media) =>
        Tmdb("tv", media.SeriesTmdbId) is { } series && media is { Season: { } season, Episode: { } episode }
            ? string.Create(CultureInfo.InvariantCulture, $"{series}/season/{season}/episode/{episode}")
            : null;
}
