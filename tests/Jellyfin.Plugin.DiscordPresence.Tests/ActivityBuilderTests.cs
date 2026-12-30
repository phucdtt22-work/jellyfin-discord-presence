using System.Text.Json;
using Jellyfin.Plugin.DiscordPresence.Configuration;
using Jellyfin.Plugin.DiscordPresence.Discord;
using Jellyfin.Plugin.DiscordPresence.Media;
using Jellyfin.Plugin.DiscordPresence.Presence;

namespace Jellyfin.Plugin.DiscordPresence.Tests;

public class ActivityBuilderTests
{
    private static readonly UserSettings _settings = new();
    private static readonly DateTimeOffset _now = DateTimeOffset.UtcNow;

    private static Activity Build(MediaSnapshot media, UserSettings? settings = null, string? art = null) =>
        ActivityBuilder.Build(media, settings ?? _settings, "1", "Jellyfin", art);

    [Fact]
    public void Movie_ShowsTitleYearGenresAndLinks()
    {
        var a = Build(Samples.Get(MediaKind.Movie, false), art: "https://image.tmdb.org/t/p/w500/a.jpg");
        Assert.Equal(ActivityType.Watching, a.Type);
        Assert.Equal("Big Buck Bunny (2008)", a.Details);
        Assert.Equal("Animation, Comedy", a.State);
        Assert.Equal("https://www.imdb.com/title/tt1254207/", a.DetailsUrl);
        Assert.Equal("https://image.tmdb.org/t/p/w500/a.jpg", a.Assets!.LargeImage);
        Assert.Null(a.Assets.SmallImage);
        Assert.Equal(2, a.Buttons!.Count);
        Assert.Equal(596_000, a.Timestamps!.End - a.Timestamps.Start);
    }

    [Fact]
    public void Movie_DoesNotRepeatTheYear() =>
        Assert.Equal("Heat (1995)", Build(new MediaSnapshot { Kind = MediaKind.Movie, Title = "Heat (1995)", Year = 1995 }).Details);

    [Fact]
    public void Episode_LinksSeriesAndEpisode()
    {
        var media = Samples.Get(MediaKind.Episode, false) with { SeriesImdbId = null, SeriesTmdbId = "42", EpisodeEnd = 2 };
        var a = Build(media);
        Assert.Equal("Pioneer One", a.Details);
        Assert.Equal("S01E01-E02 · Earthfall", a.State);
        Assert.Equal("https://www.themoviedb.org/tv/42", a.DetailsUrl);
        Assert.Equal("https://www.themoviedb.org/tv/42/season/1/episode/1", a.StateUrl);
        Assert.Equal("Season 1", a.Assets!.LargeText);
    }

    [Fact]
    public void Music_IsListening()
    {
        var a = Build(Samples.Get(MediaKind.Music, false), _settings with { MusicLinks = MusicLinkService.Spotify });
        Assert.Equal(ActivityType.Listening, a.Type);
        Assert.Equal("Nine Inch Nails", a.State);
        Assert.Equal("https://open.spotify.com/search/Nine%20Inch%20Nails%20Ghosts%20I", a.DetailsUrl);
        Assert.Equal(ActivityBuilder.FallbackImage, a.Assets!.LargeImage);
    }

    [Fact]
    public void Paused_CountsUpAndShowsBadge()
    {
        var media = Samples.Get(MediaKind.Movie, true);
        var a = Build(media);
        Assert.StartsWith("Paused · ", a.State, StringComparison.Ordinal);
        Assert.Equal(media.PausedAt!.Value.ToUnixTimeMilliseconds(), a.Timestamps!.Start);
        Assert.Null(a.Timestamps.End);
        Assert.Equal(ActivityBuilder.PausedImage, a.Assets!.SmallImage);
    }

    [Fact]
    public void LiveTv_HasNoProgress() => Assert.Null(Build(Samples.Get(MediaKind.LiveTv, false)).Timestamps);

    [Fact]
    public void SwitchedOffParts_AreLeftOut()
    {
        var a = Build(
            Samples.Get(MediaKind.Movie, false),
            _settings with { ShowArtwork = false, ShowButtons = false, ShowLinks = false, ShowProgress = false },
            "https://example.com/a.jpg");
        Assert.Null(a.DetailsUrl);
        Assert.Null(a.Buttons);
        Assert.Null(a.Timestamps);
        Assert.Null(a.Assets!.LargeUrl);
        Assert.Equal(ActivityBuilder.FallbackImage, a.Assets.LargeImage);
    }

    [Fact]
    public void LongText_IsCutToDiscordsLimitWithoutSplittingEmoji()
    {
        var a = Build(new MediaSnapshot { Kind = MediaKind.Other, Title = new string('a', 126) + "😀😀" });
        Assert.True(a.Details!.Length <= 128);
        Assert.False(char.IsHighSurrogate(a.Details[^2]));
        Assert.Null(a.State);
    }

    [Theory]
    [InlineData("nope")]
    [InlineData("tt12/../evil")]
    public void InvalidProviderIds_DoNotBecomeLinks(string id) =>
        Assert.Null(Build(new MediaSnapshot { Kind = MediaKind.Movie, Title = "x", ImdbId = id, TmdbId = id }).DetailsUrl);

    [Fact]
    public void Payload_UsesDiscordsFormat()
    {
        var json = JsonSerializer.Serialize(Build(Samples.Get(MediaKind.LiveTv, false)), Activity.JsonOptions);
        Assert.Contains("\"type\":3", json, StringComparison.Ordinal);
        Assert.Contains("\"platform\":\"desktop\"", json, StringComparison.Ordinal);
        Assert.DoesNotContain("null", json, StringComparison.Ordinal);
    }

    [Fact]
    public void ShouldShare_RespectsEveryFilter()
    {
        var library = Guid.NewGuid();
        var media = Samples.Get(MediaKind.Movie, false) with { Libraries = [library] };
        Assert.True(ActivityBuilder.ShouldShare(media, _settings, _now));
        Assert.False(ActivityBuilder.ShouldShare(media, _settings with { Enabled = false }, _now));
        Assert.False(ActivityBuilder.ShouldShare(media, _settings with { ShareMovies = false }, _now));
        Assert.False(ActivityBuilder.ShouldShare(media, _settings with { ExcludedLibraries = [library] }, _now));
        Assert.False(ActivityBuilder.ShouldShare(media, _settings with { IgnoredClients = "kodi, jellyfin web" }, _now));
        Assert.False(ActivityBuilder.ShouldShare(Samples.Get(MediaKind.Other, false), _settings, _now));
    }

    [Fact]
    public void ShouldShare_HidesPausedPlaybackAfterAWhile()
    {
        var media = Samples.Get(MediaKind.Movie, true) with { PausedAt = _now.AddMinutes(-20) };
        Assert.False(ActivityBuilder.ShouldShare(media, _settings, _now));
        Assert.True(ActivityBuilder.ShouldShare(media, _settings with { ClearPausedAfterMinutes = 0 }, _now));
        Assert.False(ActivityBuilder.ShouldShare(media, _settings with { ClearPausedAfterMinutes = 0, ShowPaused = false }, _now));
    }

    [Fact]
    public void LooksSame_IgnoresJitterButNotSeeks()
    {
        var a = Build(Samples.Get(MediaKind.Movie, false));
        Activity Shift(int ms) => a with { Timestamps = new() { Start = a.Timestamps!.Start + ms, End = a.Timestamps.End + ms } };
        var tolerance = TimeSpan.FromSeconds(4);
        Assert.True(Activity.LooksSame(a, Shift(1500), tolerance));
        Assert.False(Activity.LooksSame(a, Shift(30_000), tolerance));
        Assert.False(Activity.LooksSame(a, a with { Buttons = null }, tolerance));
        Assert.False(Activity.LooksSame(a, null, tolerance));
    }
}
