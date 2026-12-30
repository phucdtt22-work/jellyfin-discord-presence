using System.Globalization;
using Jellyfin.Plugin.DiscordPresence.Configuration;
using Jellyfin.Plugin.DiscordPresence.Discord;
using Jellyfin.Plugin.DiscordPresence.Media;

namespace Jellyfin.Plugin.DiscordPresence.Presence;

/// <summary>Turns playback into a Discord activity.</summary>
internal static class ActivityBuilder
{
    /// <summary>Shown when there is no poster.</summary>
    public const string FallbackImage =
        "https://raw.githubusercontent.com/jellyfin/jellyfin-ux/master/branding/android/mobile/fastlane/icon.png";

    /// <summary>Badge shown while playback is paused.</summary>
    public const string PausedImage =
        "https://raw.githubusercontent.com/phucdtt22-work/jellyfin-discord-presence/main/assets/paused.png";

    private const int MaxText = 128;
    private const int MaxUrl = 256;

    /// <summary>Decides whether the user wants to share this playback.</summary>
    /// <param name="media">Playback.</param>
    /// <param name="settings">User settings.</param>
    /// <param name="now">Current time.</param>
    /// <returns>True when it may be shown.</returns>
    public static bool ShouldShare(MediaSnapshot media, UserSettings settings, DateTimeOffset now)
    {
        var kindAllowed = media.Kind switch
        {
            MediaKind.Movie => settings.ShareMovies,
            MediaKind.Episode => settings.ShareEpisodes,
            MediaKind.Music => settings.ShareMusic,
            MediaKind.LiveTv => settings.ShareLiveTv,
            _ => settings.ShareOther,
        };

        if (!settings.Enabled || !kindAllowed || media.Libraries.Any(settings.ExcludedLibraries.Contains))
        {
            return false;
        }

        if (settings.IgnoredClients
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Any(name => media.Client.Contains(name, StringComparison.OrdinalIgnoreCase)))
        {
            return false;
        }

        return !media.IsPaused
            || (settings.ShowPaused
                && (settings.ClearPausedAfterMinutes == 0
                    || now - (media.PausedAt ?? now) < TimeSpan.FromMinutes(settings.ClearPausedAfterMinutes)));
    }

    /// <summary>Builds the activity.</summary>
    /// <param name="media">Playback.</param>
    /// <param name="settings">User settings.</param>
    /// <param name="applicationId">Application ID.</param>
    /// <param name="activityName">Name after "Watching" or "Listening to".</param>
    /// <param name="artworkUrl">Poster URL, or null for the fallback.</param>
    /// <returns>The activity.</returns>
    public static Activity Build(
        MediaSnapshot media,
        UserSettings settings,
        string applicationId,
        string activityName,
        string? artworkUrl)
    {
        var templates = media.Kind switch
        {
            MediaKind.Movie => settings.Movie,
            MediaKind.Episode => settings.Episode,
            MediaKind.Music => settings.Music,
            MediaKind.LiveTv => settings.LiveTv,
            _ => settings.Other,
        };

        var details = Template.Render(templates.Details, key => Value(media, key));
        var state = Template.Render(templates.State, key => Value(media, key));
        if (details.Length == 0)
        {
            details = media.Title;
        }

        if (media.IsPaused)
        {
            state = state.Length == 0 ? "Paused" : "Paused · " + state;
        }

        var links = MediaLinks.For(media, settings.MusicLinks);
        var name = Fit(activityName) ?? "Jellyfin";

        return new Activity
        {
            ApplicationId = applicationId,
            Name = name,
            Type = media.IsAudio ? ActivityType.Listening : ActivityType.Watching,
            StatusDisplayType = (int)(settings.StatusLine == StatusLine.State && state.Length == 0
                ? StatusLine.Details
                : settings.StatusLine),
            Details = Fit(details),
            DetailsUrl = settings.ShowLinks ? Link(links.Title) : null,
            State = Fit(state),
            StateUrl = settings.ShowLinks && state.Length > 0 ? Link(links.Subtitle) : null,
            Timestamps = Timestamps(media, settings),
            Assets = new ActivityAssets
            {
                LargeImage = settings.ShowArtwork ? Link(artworkUrl) ?? FallbackImage : FallbackImage,
                LargeText = Fit(HoverText(media)),
                LargeUrl = settings.ShowLinks ? Link(links.Title) : null,
                SmallImage = media.IsPaused ? PausedImage : null,
                SmallText = media.IsPaused ? "Paused" : null,
            },
            Buttons = settings.ShowButtons && links.Buttons.Count > 0
                ? [.. links.Buttons.Where(b => Link(b.Url) is not null).Take(2)]
                : null,
        };
    }

    /// <summary>Formats an episode number such as S01E02 or S01E02-E03.</summary>
    /// <param name="media">Playback.</param>
    /// <returns>The number, or null when unknown.</returns>
    internal static string? EpisodeNumber(MediaSnapshot media)
    {
        if (media.Episode is not { } episode)
        {
            return null;
        }

        var text = string.Create(CultureInfo.InvariantCulture, $"E{episode:00}");
        if (media.EpisodeEnd is { } end && end > episode)
        {
            text += string.Create(CultureInfo.InvariantCulture, $"-E{end:00}");
        }

        return media.Season is { } season ? string.Create(CultureInfo.InvariantCulture, $"S{season:00}") + text : text;
    }

    private static string? Value(MediaSnapshot media, string key) => key switch
    {
        "title" => media.Title,
        "year" => Year(media),
        "genres" => string.Join(", ", media.Genres.Take(3)),
        "series" => media.Series ?? media.Title,
        "season" => media.Season?.ToString(CultureInfo.InvariantCulture),
        "episode" => EpisodeNumber(media),
        "artist" => media.Artists.Count > 0 ? media.Artists[0] : null,
        "artists" => string.Join(", ", media.Artists),
        "album" => media.Album,
        "channel" => media.Channel,
        "rating" => media.Rating?.ToString("0.0", CultureInfo.InvariantCulture),
        "client" => media.Client,
        "device" => media.Device,
        _ => null,
    };

    // Unidentified files are often named "Title (2008)", so do not repeat the year.
    private static string? Year(MediaSnapshot media)
    {
        var year = media.Year?.ToString(CultureInfo.InvariantCulture);
        return year is not null && media.Title.EndsWith($"({year})", StringComparison.Ordinal) ? null : year;
    }

    private static string HoverText(MediaSnapshot media) => media.Kind switch
    {
        MediaKind.Music => media.Album ?? media.Title,
        MediaKind.Episode => media.Season switch
        {
            null => media.Series ?? media.Title,
            0 => "Specials",
            { } n => string.Create(CultureInfo.InvariantCulture, $"Season {n}"),
        },
        MediaKind.LiveTv => media.Channel ?? media.Title,
        _ => media.Rating is { } r and > 0
            ? string.Create(CultureInfo.InvariantCulture, $"{media.Title} · ★ {r:0.0}")
            : media.Title,
    };

    private static ActivityTimestamps? Timestamps(MediaSnapshot media, UserSettings settings)
    {
        if (!settings.ShowProgress)
        {
            return null;
        }

        if (media.IsPaused)
        {
            // Without an end Discord counts up, which reads as "paused for".
            return new ActivityTimestamps { Start = (media.PausedAt ?? media.CapturedAt).ToUnixTimeMilliseconds() };
        }

        var start = media.CapturedAt - media.Position;
        return media.Duration is { } duration && duration > TimeSpan.Zero && media.Kind != MediaKind.LiveTv
            ? new ActivityTimestamps
            {
                Start = start.ToUnixTimeMilliseconds(),
                End = (start + duration).ToUnixTimeMilliseconds(),
            }
            : null;
    }

    private static string? Link(string? url) =>
        !string.IsNullOrEmpty(url) && url.Length <= MaxUrl && url.StartsWith("https://", StringComparison.Ordinal) ? url : null;

    private static string? Fit(string? text)
    {
        text = text?.Trim();
        if (string.IsNullOrEmpty(text) || text.Length <= MaxText)
        {
            return string.IsNullOrEmpty(text) ? null : text;
        }

        // Never cut an emoji in half.
        var cut = char.IsHighSurrogate(text[MaxText - 2]) ? MaxText - 2 : MaxText - 1;
        return text[..cut] + "…";
    }
}
