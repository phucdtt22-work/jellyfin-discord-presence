using System.Collections.Concurrent;
using Jellyfin.Plugin.DiscordPresence.Accounts;
using Jellyfin.Plugin.DiscordPresence.Configuration;
using Jellyfin.Plugin.DiscordPresence.Discord;
using Jellyfin.Plugin.DiscordPresence.Media;
using MediaBrowser.Controller.Entities;
using MediaBrowser.Controller.Library;
using MediaBrowser.Controller.Session;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.DiscordPresence.Presence;

/// <summary>Follows playback on the server and decides what each linked user shows.</summary>
public sealed class PresenceManager : IHostedService, IDisposable
{
    private readonly ISessionManager _sessions;
    private readonly IDiscordClient _discord;
    private readonly IAccountStore _accounts;
    private readonly LinkService _links;
    private readonly SnapshotFactory _snapshots;
    private readonly ArtworkResolver _artwork;
    private readonly ILogger<PresenceManager> _logger;
    private readonly ConcurrentDictionary<string, Playback> _playing = new();
    private readonly ConcurrentDictionary<Guid, Activity> _tests = new();
    private readonly Dictionary<Guid, PresenceWorker> _workers = [];
    private readonly Lock _lock = new();
    private Timer? _pauseTimer;
    private bool _stopped;

    /// <summary>Initializes a new instance of the <see cref="PresenceManager"/> class.</summary>
    /// <param name="sessions">Session manager.</param>
    /// <param name="discord">Discord client.</param>
    /// <param name="accounts">Account store.</param>
    /// <param name="links">Link service.</param>
    /// <param name="snapshots">Snapshot factory.</param>
    /// <param name="artwork">Artwork resolver.</param>
    /// <param name="logger">Logger.</param>
    public PresenceManager(
        ISessionManager sessions,
        IDiscordClient discord,
        IAccountStore accounts,
        LinkService links,
        SnapshotFactory snapshots,
        ArtworkResolver artwork,
        ILogger<PresenceManager> logger)
    {
        _sessions = sessions;
        _discord = discord;
        _accounts = accounts;
        _links = links;
        _snapshots = snapshots;
        _artwork = artwork;
        _logger = logger;
    }

    private static PluginConfiguration Configuration => Plugin.Instance?.Configuration ?? new PluginConfiguration();

    /// <inheritdoc />
    public Task StartAsync(CancellationToken cancellationToken)
    {
        _sessions.PlaybackStart += OnProgress;
        _sessions.PlaybackProgress += OnProgress;
        _sessions.PlaybackStopped += OnStopped;
        _sessions.SessionEnded += OnSessionEnded;
        _links.Linked += OnLinked;
        _pauseTimer = new Timer(_ => HidePausedPlayback(), null, TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(30));
        return Task.CompletedTask;
    }

    /// <inheritdoc />
    public async Task StopAsync(CancellationToken cancellationToken)
    {
        _sessions.PlaybackStart -= OnProgress;
        _sessions.PlaybackProgress -= OnProgress;
        _sessions.PlaybackStopped -= OnStopped;
        _sessions.SessionEnded -= OnSessionEnded;
        _links.Linked -= OnLinked;
        Dispose();

        List<PresenceWorker> workers;
        lock (_lock)
        {
            _stopped = true;
            workers = [.. _workers.Values];
            _workers.Clear();
        }

        await Task.WhenAll(workers.Select(w => w.DisposeAsync().AsTask())).ConfigureAwait(false);
    }

    /// <inheritdoc />
    public void Dispose()
    {
        _pauseTimer?.Dispose();
        _pauseTimer = null;
    }

    /// <summary>Recalculates what a user shows, for example after a settings change.</summary>
    /// <param name="userId">Jellyfin user ID.</param>
    public void Refresh(Guid userId)
    {
        var account = _accounts.Get(userId);
        if (account.Tokens is null)
        {
            return;
        }

        var activity = _tests.GetValueOrDefault(userId) ?? CurrentActivity(account);
        lock (_lock)
        {
            if (_stopped)
            {
                return;
            }

            if (!_workers.TryGetValue(userId, out var worker))
            {
                if (activity is null)
                {
                    return;
                }

                worker = new PresenceWorker(userId, _discord, _accounts, new PresenceTimings(), _logger);
                _workers.Add(userId, worker);
            }

            worker.Set(activity);
        }
    }

    /// <summary>Shows a sample activity for a short while.</summary>
    /// <param name="userId">Jellyfin user ID.</param>
    /// <param name="activity">Sample activity.</param>
    /// <param name="duration">How long to show it.</param>
    public void ShowTest(Guid userId, Activity activity, TimeSpan duration)
    {
        _tests[userId] = activity;
        Refresh(userId);
        _ = Task.Delay(duration).ContinueWith(
            _ =>
            {
                if (_tests.TryRemove(KeyValuePair.Create(userId, activity)))
                {
                    Refresh(userId);
                }
            },
            TaskScheduler.Default);
    }

    /// <summary>Removes the activity and forgets the Discord account. Settings are kept.</summary>
    /// <param name="userId">Jellyfin user ID.</param>
    /// <returns>A task.</returns>
    public async Task UnlinkAsync(Guid userId)
    {
        _links.Cancel(userId);
        _tests.TryRemove(userId, out _);
        PresenceWorker? worker;
        lock (_lock)
        {
            _workers.Remove(userId, out worker);
        }

        if (worker is not null)
        {
            await worker.DisposeAsync().ConfigureAwait(false);
        }

        var account = _accounts.Get(userId);
        _accounts.Update(userId, a => a with { Tokens = null, Discord = null });
        if (account.Tokens is { } tokens)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try
            {
                await _discord.RevokeAsync(account.ApplicationId, tokens.RefreshToken, timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("Discord did not confirm that the access of user {UserId} was revoked", userId);
            }
        }
    }

    private Activity? CurrentActivity(LinkedAccount account)
    {
        var now = DateTimeOffset.UtcNow;
        var configuration = Configuration;

        // Playing beats paused, and among equals the one started last wins.
        var best = _playing.Values
            .Where(p => p.UserId == account.UserId && ActivityBuilder.ShouldShare(p.Media, account.Settings, now))
            .OrderBy(p => p.Media.IsPaused)
            .ThenByDescending(p => p.StartedAt)
            .FirstOrDefault();
        if (best is null)
        {
            return null;
        }

        string? artwork = null;
        if (account.Settings.ShowArtwork)
        {
            var task = _artwork.ResolveAsync(best.Item, best.Media, configuration);
            if (task.IsCompletedSuccessfully)
            {
                artwork = task.Result;
            }
            else if (!task.IsCompleted)
            {
                _ = task.ContinueWith(_ => Refresh(account.UserId), TaskScheduler.Default);
            }
        }

        return ActivityBuilder.Build(best.Media, account.Settings, account.ApplicationId, configuration.ActivityName, artwork);
    }

    private void OnProgress(object? sender, PlaybackProgressEventArgs e)
    {
        try
        {
            if (e.Session is not { } session || e.Item is not { } item || session.UserId == Guid.Empty
                || _accounts.Get(session.UserId).Tokens is null)
            {
                return;
            }

            var media = _snapshots.Create(session, item, e.PlaybackPositionTicks, e.IsPaused);
            _playing.AddOrUpdate(
                session.Id,
                _ => new Playback(session.UserId, item, media, media.CapturedAt),
                (_, old) => old.Media.ItemId == media.ItemId && old.UserId == session.UserId
                    ? old with { Item = item, Media = media with { PausedAt = media.IsPaused ? old.Media.PausedAt ?? media.PausedAt : null } }
                    : new Playback(session.UserId, item, media, media.CapturedAt));
            Refresh(session.UserId);
        }
        catch (Exception ex)
        {
            // Other listeners of the same event must not suffer.
            _logger.LogError(ex, "A playback report could not be processed");
        }
    }

    private void OnStopped(object? sender, PlaybackStopEventArgs e) => Remove(e.Session?.Id);

    private void OnSessionEnded(object? sender, SessionEventArgs e) => Remove(e.SessionInfo?.Id);

    private void OnLinked(object? sender, Guid userId) => Refresh(userId);

    private void Remove(string? sessionId)
    {
        if (sessionId is not null && _playing.TryRemove(sessionId, out var playback))
        {
            Refresh(playback.UserId);
        }
    }

    private void HidePausedPlayback()
    {
        foreach (var userId in _playing.Values.Where(p => p.Media.IsPaused).Select(p => p.UserId).Distinct())
        {
            Refresh(userId);
        }
    }

    private sealed record Playback(Guid UserId, BaseItem Item, MediaSnapshot Media, DateTimeOffset StartedAt);
}
