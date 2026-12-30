using System.Collections.Concurrent;
using Jellyfin.Plugin.DiscordPresence.Configuration;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Entities.Audio;
using MediaBrowser.Controller.Entities.TV;
using MediaBrowser.Controller.LiveTv;
using MediaBrowser.Controller.Providers;
using MediaBrowser.Model.Entities;
using MediaBrowser.Model.Providers;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.DiscordPresence.Media;

/// <summary>Finds a poster that Discord can load.</summary>
public sealed class ArtworkResolver
{
    private const int MaxCacheEntries = 2000;
    private static readonly TimeSpan _found = TimeSpan.FromHours(24);
    private static readonly TimeSpan _missing = TimeSpan.FromMinutes(15);

    private readonly IProviderManager _providers;
    private readonly IHttpClientFactory _http;
    private readonly ILogger<ArtworkResolver> _logger;
    private readonly ConcurrentDictionary<Guid, (Task<string?> Url, DateTimeOffset ExpiresAt)> _cache = new();

    /// <summary>Initializes a new instance of the <see cref="ArtworkResolver"/> class.</summary>
    /// <param name="providers">Provider manager.</param>
    /// <param name="http">HTTP client factory.</param>
    /// <param name="logger">Logger.</param>
    public ArtworkResolver(IProviderManager providers, IHttpClientFactory http, ILogger<ArtworkResolver> logger)
    {
        _providers = providers;
        _http = http;
        _logger = logger;
    }

    /// <summary>Gets the artwork URL for an item.</summary>
    /// <param name="item">Playing item.</param>
    /// <param name="media">Snapshot of the same item.</param>
    /// <param name="configuration">Server-wide settings.</param>
    /// <returns>The URL, or null when there is none.</returns>
    public Task<string?> ResolveAsync(BaseItem item, MediaSnapshot media, PluginConfiguration configuration)
    {
        var source = PosterItem(item);
        switch (configuration.ArtworkSource)
        {
            case ArtworkSource.None:
                return Task.FromResult<string?>(null);
            case ArtworkSource.Server:
                return Task.FromResult(ServerImage(source, configuration.PublicServerUrl));
        }

        var now = DateTimeOffset.UtcNow;
        if (_cache.TryGetValue(source.Id, out var cached)
            && (!cached.Url.IsCompleted || cached.ExpiresAt > now))
        {
            return cached.Url;
        }

        if (_cache.Count >= MaxCacheEntries)
        {
            _cache.Clear();
        }

        var task = FindPublicImageAsync(source, media);
        _cache[source.Id] = (task, now + _missing);
        _ = task.ContinueWith(
            t => _cache[source.Id] = (t, DateTimeOffset.UtcNow + (t.Result is null ? _missing : _found)),
            CancellationToken.None,
            TaskContinuationOptions.OnlyOnRanToCompletion,
            TaskScheduler.Default);
        return task;
    }

    /// <summary>Picks a size that loads quickly. TMDB's originals can be several megabytes.</summary>
    /// <param name="url">Image URL.</param>
    /// <returns>The URL of a smaller version where one is known.</returns>
    internal static string Shrink(string url) =>
        url.Contains("//image.tmdb.org/t/p/", StringComparison.Ordinal)
            ? url.Replace("/t/p/original/", "/t/p/w500/", StringComparison.Ordinal)
            : url;

    /// <summary>Upgrades an image URL to HTTPS where the host is known to support it.</summary>
    /// <param name="url">Image URL.</param>
    /// <returns>An HTTPS URL, or null.</returns>
    internal static string? Secure(string? url)
    {
        if (!Uri.TryCreate(url, UriKind.Absolute, out var uri))
        {
            return null;
        }

        var knownHost = uri.Host is "coverartarchive.org" or "image.tmdb.org" || uri.Host.EndsWith(".archive.org", StringComparison.Ordinal);
        return uri.Scheme == Uri.UriSchemeHttps ? url
            : knownHost ? "https://" + url![(url!.IndexOf("://", StringComparison.Ordinal) + 3)..]
            : null;
    }

    private static BaseItem PosterItem(BaseItem item) => item switch
    {
        Episode { Series: { } series } => series,
        Audio { AlbumEntity: { } album } => album,
        _ => item,
    };

    private static string? ServerImage(BaseItem item, string? publicUrl)
    {
        if (!Uri.TryCreate(publicUrl?.Trim(), UriKind.Absolute, out var root) || root.Scheme != Uri.UriSchemeHttps
            || item.GetImageInfo(ImageType.Primary, 0) is not { } image)
        {
            return null;
        }

        // The version makes Discord notice when the poster is replaced.
        return $"{root.AbsoluteUri.TrimEnd('/')}/Items/{item.Id:N}/Images/Primary?maxHeight=512&v={image.DateModified.Ticks:x}";
    }

    private async Task<string?> FindPublicImageAsync(BaseItem item, MediaSnapshot media)
    {
        // Runs in the background so that playback reports are never held up.
        await Task.Yield();

        if (item is not LiveTvChannel)
        {
            try
            {
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(20));
                var images = await _providers.GetAvailableRemoteImages(
                    item,
                    new RemoteImageQuery(string.Empty) { ImageType = ImageType.Primary },
                    timeout.Token).ConfigureAwait(false);
                if (images.Where(i => i.Type == ImageType.Primary).Select(i => Secure(i.Url)).FirstOrDefault(u => u is not null) is { } url)
                {
                    return Shrink(url);
                }
            }
            catch (Exception ex)
            {
                _logger.LogDebug(ex, "No remote images for item {ItemId}", item.Id);
            }
        }

        return await FindCoverAsync("release", media.ReleaseId).ConfigureAwait(false)
            ?? await FindCoverAsync("release-group", media.ReleaseGroupId).ConfigureAwait(false);
    }

    private async Task<string?> FindCoverAsync(string type, string? id)
    {
        if (!Guid.TryParse(id, out var guid))
        {
            return null;
        }

        var url = $"https://coverartarchive.org/{type}/{guid}/front-500";
        try
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            using var request = new HttpRequestMessage(HttpMethod.Head, url);
            request.Headers.TryAddWithoutValidation("User-Agent", $"JellyfinDiscordPresence ({Plugin.ProjectUrl})");
            using var response = await _http.CreateClient().SendAsync(request, timeout.Token).ConfigureAwait(false);
            return response.IsSuccessStatusCode ? url : null;
        }
        catch (Exception ex) when (ex is HttpRequestException or OperationCanceledException)
        {
            return null;
        }
    }
}
