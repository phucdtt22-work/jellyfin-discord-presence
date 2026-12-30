using System.Text.Json;
using Jellyfin.Plugin.DiscordPresence.Accounts;
using Jellyfin.Plugin.DiscordPresence.Discord;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.DiscordPresence.Presence;

/// <summary>Timing rules of a <see cref="PresenceWorker"/>.</summary>
internal sealed record PresenceTimings
{
    /// <summary>Gets the wait that merges bursts of changes, such as skipping tracks.</summary>
    public TimeSpan Debounce { get; init; } = TimeSpan.FromMilliseconds(1200);

    /// <summary>Gets the period of Discord's rate limit.</summary>
    public TimeSpan Window { get; init; } = TimeSpan.FromSeconds(21);

    /// <summary>Gets the updates allowed per period. Discord allows five.</summary>
    public int UpdatesPerWindow { get; init; } = 4;

    /// <summary>Gets the time between refreshes. Discord drops sessions after 20 minutes.</summary>
    public TimeSpan KeepAlive { get; init; } = TimeSpan.FromMinutes(8);

    /// <summary>Gets the first wait after a failure. It doubles up to five minutes.</summary>
    public TimeSpan Backoff { get; init; } = TimeSpan.FromSeconds(5);

    /// <summary>Gets the drift that is corrected on the progress bar.</summary>
    public TimeSpan Tolerance { get; init; } = TimeSpan.FromSeconds(4);
}

/// <summary>
/// Keeps one Discord account in sync with the activity it should show. Only the latest activity
/// matters, so intermediate ones are skipped rather than queued.
/// </summary>
internal sealed class PresenceWorker : IAsyncDisposable
{
    private static readonly TimeSpan _maxBackoff = TimeSpan.FromMinutes(5);
    private static readonly TimeSpan _refreshEarly = TimeSpan.FromHours(12);

    private readonly Guid _userId;
    private readonly IDiscordClient _discord;
    private readonly IAccountStore _accounts;
    private readonly PresenceTimings _timings;
    private readonly ILogger _logger;
    private readonly CancellationTokenSource _stop = new();
    private readonly SemaphoreSlim _signal = new(0, 1);
    private readonly Queue<DateTimeOffset> _recent = new();
    private readonly Task _loop;

    private volatile Activity? _desired;
    private Activity? _shown;
    private Activity? _rejected;
    private string? _session;
    private DateTimeOffset _keepAliveAt;

    /// <summary>Initializes a new instance of the <see cref="PresenceWorker"/> class.</summary>
    /// <param name="userId">Jellyfin user ID.</param>
    /// <param name="discord">Discord client.</param>
    /// <param name="accounts">Account store.</param>
    /// <param name="timings">Timing rules.</param>
    /// <param name="logger">Logger.</param>
    public PresenceWorker(Guid userId, IDiscordClient discord, IAccountStore accounts, PresenceTimings timings, ILogger logger)
    {
        _userId = userId;
        _discord = discord;
        _accounts = accounts;
        _timings = timings;
        _logger = logger;
        _loop = Task.Run(RunAsync);
    }

    /// <summary>Sets the activity to show, or null to show nothing.</summary>
    /// <param name="activity">Activity.</param>
    public void Set(Activity? activity)
    {
        _desired = activity;
        Wake();
    }

    /// <summary>Removes the activity and stops.</summary>
    /// <returns>A task.</returns>
    public async ValueTask DisposeAsync()
    {
        await _stop.CancelAsync().ConfigureAwait(false);
        await _loop.ConfigureAwait(false);
        if (_session is not null && _accounts.Get(_userId).Tokens is { } tokens)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(4));
            try
            {
                await _discord.ClearActivityAsync(tokens.AccessToken, _session, timeout.Token).ConfigureAwait(false);
            }
            catch (OperationCanceledException)
            {
                // Discord removes the session on its own after 20 minutes.
            }
        }

        _stop.Dispose();
        _signal.Dispose();
    }

    private void Wake()
    {
        try
        {
            _signal.Release();
        }
        catch (Exception ex) when (ex is SemaphoreFullException or ObjectDisposedException)
        {
            // Already awake, or stopped.
        }
    }

    private async Task RunAsync()
    {
        var failures = 0;
        while (!_stop.IsCancellationRequested)
        {
            try
            {
                await _signal.WaitAsync(UntilKeepAlive(), _stop.Token).ConfigureAwait(false);
                await Task.Delay(_timings.Debounce, _stop.Token).ConfigureAwait(false);

                var retry = await SyncAsync(_stop.Token).ConfigureAwait(false);
                if (retry is null)
                {
                    failures = 0;
                    continue;
                }

                var backoff = TimeSpan.FromTicks(Math.Min(_maxBackoff.Ticks, _timings.Backoff.Ticks << Math.Min(failures++, 6)));
                await Task.Delay(retry > TimeSpan.Zero ? retry.Value : backoff, _stop.Token).ConfigureAwait(false);
                Wake();
            }
            catch (OperationCanceledException) when (_stop.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                _logger.LogError(ex, "Updating the Discord presence failed for user {UserId}", _userId);
                await Task.Delay(_timings.Backoff, CancellationToken.None).ConfigureAwait(false);
            }
        }
    }

    private TimeSpan UntilKeepAlive()
    {
        if (_shown is null)
        {
            return Timeout.InfiniteTimeSpan;
        }

        var left = _keepAliveAt - DateTimeOffset.UtcNow;
        return left > TimeSpan.Zero ? left : TimeSpan.Zero;
    }

    /// <summary>Makes Discord show the desired activity.</summary>
    /// <returns>Null when done, zero to retry with backoff, or the wait Discord asked for.</returns>
    private async Task<TimeSpan?> SyncAsync(CancellationToken cancellationToken)
    {
        if (_desired is null ? _session is null : !NeedsUpdate(_desired))
        {
            return null;
        }

        if (await GetAccessTokenAsync(false, cancellationToken).ConfigureAwait(false) is not { } access)
        {
            return IsLinked ? TimeSpan.Zero : null;
        }

        if (_desired is null)
        {
            return await ClearAsync(access, cancellationToken).ConfigureAwait(false);
        }

        await WaitForBudgetAsync(cancellationToken).ConfigureAwait(false);

        // The wait can be long, so send whatever is current now.
        if (_desired is not { } activity)
        {
            return await ClearAsync(access, cancellationToken).ConfigureAwait(false);
        }

        return await ShowAsync(access, activity, cancellationToken).ConfigureAwait(false);
    }

    private bool IsLinked => _accounts.Get(_userId).Tokens is not null;

    private bool NeedsUpdate(Activity desired) =>
        (_rejected is null || !Activity.LooksSame(desired, _rejected, _timings.Tolerance))
        && (DateTimeOffset.UtcNow >= _keepAliveAt || !Activity.LooksSame(desired, _shown, _timings.Tolerance));

    private async Task<TimeSpan?> ShowAsync(string access, Activity activity, CancellationToken cancellationToken)
    {
        var result = await SendAsync(access, activity, cancellationToken).ConfigureAwait(false);
        if (result.Status == DiscordStatus.UnknownSession)
        {
            _session = null;
            result = await SendAsync(access, activity, cancellationToken).ConfigureAwait(false);
        }

        if (result.Status == DiscordStatus.Rejected)
        {
            // An odd link or image should not cost the user the whole card.
            var plain = activity with
            {
                DetailsUrl = null,
                StateUrl = null,
                Buttons = null,
                Assets = new ActivityAssets { LargeImage = ActivityBuilder.FallbackImage },
            };
            result = await SendAsync(access, plain, cancellationToken).ConfigureAwait(false);
        }

        switch (result.Status)
        {
            case DiscordStatus.Ok:
                _session = result.SessionToken;
                _shown = activity;
                _rejected = null;
                _keepAliveAt = DateTimeOffset.UtcNow + _timings.KeepAlive;
                if (_logger.IsEnabled(LogLevel.Debug))
                {
                    _logger.LogDebug(
                        "Updated the Discord presence of user {UserId}: {Activity}",
                        _userId,
                        JsonSerializer.Serialize(activity, Activity.JsonOptions));
                }

                return null;
            case DiscordStatus.Unauthorized:
                return await RetryAfterRefreshAsync(cancellationToken).ConfigureAwait(false);
            case DiscordStatus.Rejected:
                _rejected = activity;
                return _shown is null ? null : await ClearAsync(access, cancellationToken).ConfigureAwait(false);
            default:
                return result.RetryAfter ?? TimeSpan.Zero;
        }
    }

    private async Task<TimeSpan?> ClearAsync(string access, CancellationToken cancellationToken)
    {
        if (_session is not null)
        {
            var result = await _discord.ClearActivityAsync(access, _session, cancellationToken).ConfigureAwait(false);
            if (result.Status == DiscordStatus.Unauthorized)
            {
                return await RetryAfterRefreshAsync(cancellationToken).ConfigureAwait(false);
            }

            if (result.Status is DiscordStatus.RateLimited or DiscordStatus.Unavailable)
            {
                return result.RetryAfter ?? TimeSpan.Zero;
            }
        }

        _session = null;
        _shown = null;
        _logger.LogDebug("Cleared the Discord presence of user {UserId}", _userId);
        return null;
    }

    private async Task<TimeSpan?> RetryAfterRefreshAsync(CancellationToken cancellationToken) =>
        await GetAccessTokenAsync(true, cancellationToken).ConfigureAwait(false) is not null || IsLinked
            ? TimeSpan.Zero
            : null;

    private Task<PresenceResult> SendAsync(string access, Activity activity, CancellationToken cancellationToken)
    {
        _recent.Enqueue(DateTimeOffset.UtcNow);
        return _discord.SetActivityAsync(access, activity, _session, cancellationToken);
    }

    private async Task WaitForBudgetAsync(CancellationToken cancellationToken)
    {
        while (true)
        {
            var now = DateTimeOffset.UtcNow;
            while (_recent.TryPeek(out var oldest) && now - oldest >= _timings.Window)
            {
                _recent.Dequeue();
            }

            if (_recent.Count < _timings.UpdatesPerWindow)
            {
                return;
            }

            await Task.Delay(_recent.Peek() + _timings.Window - now, cancellationToken).ConfigureAwait(false);
        }
    }

    private async Task<string?> GetAccessTokenAsync(bool force, CancellationToken cancellationToken)
    {
        var account = _accounts.Get(_userId);
        if (account.Tokens is not { } tokens)
        {
            _session = null;
            _shown = null;
            return null;
        }

        if (!force && tokens.ExpiresAt - DateTimeOffset.UtcNow > _refreshEarly)
        {
            return tokens.AccessToken;
        }

        // Not cancellable: the old refresh token stops working as soon as Discord answers.
        var result = await _discord.RefreshAsync(account.ApplicationId, tokens.RefreshToken, CancellationToken.None).ConfigureAwait(false);
        if (result.Tokens is not null)
        {
            // Skip the save when the user unlinked or relinked in the meantime.
            var updated = _accounts.Update(_userId, a => a.Tokens == tokens ? a with { Tokens = result.Tokens } : a);
            return updated.Tokens?.AccessToken;
        }

        if (result.Error == "unavailable")
        {
            return !force && tokens.ExpiresAt > DateTimeOffset.UtcNow ? tokens.AccessToken : null;
        }

        _logger.LogWarning("Discord access of user {UserId} was revoked ({Error}). They need to link again", _userId, result.Error);
        _accounts.Update(_userId, a => a.Tokens == tokens ? a with { Tokens = null } : a);
        _session = null;
        _shown = null;
        return null;
    }
}
