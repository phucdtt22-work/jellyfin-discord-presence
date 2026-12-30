using Jellyfin.Plugin.DiscordPresence.Media;

namespace Jellyfin.Plugin.DiscordPresence.Presence;

/// <summary>Freely licensed titles for the preview and the test button.</summary>
internal static class Samples
{
    /// <summary>Gets a sample playback.</summary>
    /// <param name="kind">Media kind.</param>
    /// <param name="paused">Whether it is paused.</param>
    /// <returns>The sample.</returns>
    public static MediaSnapshot Get(MediaKind kind, bool paused)
    {
        var now = DateTimeOffset.UtcNow;
        var sample = new MediaSnapshot
        {
            Kind = kind,
            Client = "Jellyfin Web",
            Device = "Living Room",
            IsPaused = paused,
            CapturedAt = now,
            PausedAt = paused ? now.AddMinutes(-2) : null,
        };

        return kind switch
        {
            MediaKind.Movie => sample with
            {
                Title = "Big Buck Bunny",
                Year = 2008,
                Genres = ["Animation", "Comedy"],
                Rating = 6.5f,
                ImdbId = "tt1254207",
                TmdbId = "10378",
                Duration = TimeSpan.FromSeconds(596),
                Position = TimeSpan.FromSeconds(143),
            },
            MediaKind.Episode => sample with
            {
                Title = "Earthfall",
                Series = "Pioneer One",
                Season = 1,
                Episode = 1,
                Year = 2010,
                Genres = ["Drama", "Sci-Fi"],
                SeriesImdbId = "tt1748166",
                Duration = TimeSpan.FromMinutes(33),
                Position = TimeSpan.FromMinutes(12),
            },
            MediaKind.Music => sample with
            {
                IsAudio = true,
                Title = "Ghosts I",
                Artists = ["Nine Inch Nails"],
                Album = "Ghosts I–IV",
                Year = 2008,
                Duration = TimeSpan.FromSeconds(168),
                Position = TimeSpan.FromSeconds(61),
            },
            MediaKind.LiveTv => sample with { Title = "Evening News", Channel = "Channel One" },
            _ => sample with
            {
                Title = "Summer in the mountains",
                Year = 2024,
                Duration = TimeSpan.FromMinutes(8),
                Position = TimeSpan.FromMinutes(3),
            },
        };
    }
}
