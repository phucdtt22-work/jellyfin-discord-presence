using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Entities.Movies;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.LiveTv;
using MediaBrowser.Controller.Session;
using MediaBrowser.Model.Entities;

namespace Jellyfin.Plugin.DiscordPresence.Media;

/// <summary>Reads what Discord needs from Jellyfin's library items.</summary>
public sealed class SnapshotFactory
{
    private readonly ILibraryManager _library;

    /// <summary>Initializes a new instance of the <see cref="SnapshotFactory"/> class.</summary>
    /// <param name="library">Library manager.</param>
    public SnapshotFactory(ILibraryManager library)
    {
        _library = library;
    }

    /// <summary>Describes the current playback of a session.</summary>
    /// <param name="session">Session.</param>
    /// <param name="item">Playing item.</param>
    /// <param name="positionTicks">Reported position.</param>
    /// <param name="isPaused">Whether playback is paused.</param>
    /// <returns>The snapshot.</returns>
    public MediaSnapshot Create(SessionInfo session, BaseItem item, long? positionTicks, bool isPaused)
    {
        var now = DateTimeOffset.UtcNow;
        var snapshot = new MediaSnapshot
        {
            ItemId = item.Id,
            IsAudio = item.MediaType == Jellyfin.Data.Enums.MediaType.Audio,
            Title = item.Name ?? string.Empty,
            Year = item.ProductionYear,
            Genres = item.Genres ?? [],
            Rating = item.CommunityRating,
            Client = session.Client ?? string.Empty,
            Device = session.DeviceName ?? string.Empty,
            ImdbId = item.GetProviderId(MetadataProvider.Imdb),
            TmdbId = item.GetProviderId(MetadataProvider.Tmdb),
            Libraries = [.. _library.GetCollectionFolders(item).Select(f => f.Id)],
            Duration = item.RunTimeTicks is { } ticks and > 0 ? TimeSpan.FromTicks(ticks) : null,
            Position = TimeSpan.FromTicks(Math.Max(0, positionTicks ?? session.PlayState?.PositionTicks ?? 0)),
            IsPaused = isPaused,
            CapturedAt = now,
            PausedAt = isPaused ? now : null,
        };

        return item switch
        {
            Episode episode => snapshot with
            {
                Kind = MediaKind.Episode,
                Series = episode.SeriesName,
                Season = episode.ParentIndexNumber,
                Episode = episode.IndexNumber,
                EpisodeEnd = episode.IndexNumberEnd,
                Genres = episode.Series?.Genres ?? snapshot.Genres,
                SeriesImdbId = episode.Series?.GetProviderId(MetadataProvider.Imdb),
                SeriesTmdbId = episode.Series?.GetProviderId(MetadataProvider.Tmdb),
            },
            Movie when item.ExtraType is null => snapshot with { Kind = MediaKind.Movie },
            Audio audio => snapshot with
            {
                Kind = MediaKind.Music,
                Artists = audio.Artists is { Count: > 0 } ? audio.Artists : audio.AlbumArtists ?? [],
                Album = audio.Album,
                RecordingId = item.GetProviderId(MetadataProvider.MusicBrainzRecording),
                ReleaseId = item.GetProviderId(MetadataProvider.MusicBrainzAlbum),
                ReleaseGroupId = item.GetProviderId(MetadataProvider.MusicBrainzReleaseGroup),
            },
            LiveTvChannel => snapshot with
            {
                Kind = MediaKind.LiveTv,
                Title = session.NowPlayingItem?.CurrentProgram?.Name ?? snapshot.Title,
                Channel = item.Name,
            },
            MusicVideo video => snapshot with { Artists = video.Artists ?? [], Album = video.Album },
            _ => snapshot,
        };
    }
}
