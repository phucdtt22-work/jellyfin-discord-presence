using System.Collections.Concurrent;
using Jellyfin.Plugin.DiscordPresence.Discord;
using Microsoft.Extensions.Logging;

namespace Jellyfin.Plugin.DiscordPresence.Accounts;

/// <summary>A sign-in that waits for the user to confirm a code.</summary>
/// <param name="UserCode">Code shown to the user.</param>
/// <param name="Url">Page where the user confirms it.</param>
/// <param name="ExpiresAt">Expiry.</param>
/// <param name="Error">Error code once the sign-in failed.</param>
public sealed record PendingLink(string UserCode, string Url, DateTimeOffset ExpiresAt, string? Error = null);

/// <summary>
/// Links Discord accounts with the OAuth2 device flow. It needs no redirect URL, so it works on any
/// server, including ones that are only reachable at home.
/// </summary>
public sealed class LinkService : IDisposable
{
    private readonly IDiscordClient _discord;
    private readonly IAccountStore _accounts;
    private readonly ILogger<LinkService> _logger;
    private readonly ConcurrentDictionary<Guid, Attempt> _attempts = new();

    /// <summary>Initializes a new instance of the <see cref="LinkService"/> class.</summary>
    /// <param name="discord">Discord client.</param>
    /// <param name="accounts">Account store.</param>
    /// <param name="logger">Logger.</param>
    public LinkService(IDiscordClient discord, IAccountStore accounts, ILogger<LinkService> logger)
    {
        _discord = discord;
        _accounts = accounts;
        _logger = logger;
    }

    /// <summary>Raised after an account was linked.</summary>
    public event EventHandler<Guid>? Linked;

    /// <summary>Gets the user's current sign-in attempt.</summary>
    /// <param name="userId">Jellyfin user ID.</param>
    /// <returns>The attempt, or null.</returns>
    public PendingLink? GetPending(Guid userId) => _attempts.GetValueOrDefault(userId)?.State;

    /// <summary>Starts a sign-in and replaces any earlier attempt.</summary>
    /// <param name="userId">Jellyfin user ID.</param>
    /// <param name="applicationId">Application ID.</param>
    /// <param name="cancellationToken">Cancellation token.</param>
    /// <returns>The code to show, or null when Discord refused.</returns>
    public async Task<PendingLink?> StartAsync(Guid userId, string applicationId, CancellationToken cancellationToken)
    {
        var code = await _discord.RequestDeviceCodeAsync(applicationId, cancellationToken).ConfigureAwait(false);
        if (code is null)
        {
            return null;
        }

        var attempt = new Attempt(new PendingLink(code.UserCode, code.VerificationUrl, DateTimeOffset.UtcNow + code.ExpiresIn));
        _attempts.AddOrUpdate(userId, attempt, (_, old) =>
        {
            old.Cancellation.Cancel();
            return attempt;
        });
        _ = Task.Run(() => PollAsync(userId, applicationId, code, attempt), CancellationToken.None);
        return attempt.State;
    }

    /// <summary>Drops the user's sign-in attempt.</summary>
    /// <param name="userId">Jellyfin user ID.</param>
    public void Cancel(Guid userId)
    {
        if (_attempts.TryRemove(userId, out var attempt))
        {
            attempt.Cancellation.Cancel();
        }
    }

    /// <inheritdoc />
    public void Dispose()
    {
        foreach (var userId in _attempts.Keys)
        {
            Cancel(userId);
        }
    }

    private async Task PollAsync(Guid userId, string applicationId, DeviceCode code, Attempt attempt)
    {
        var token = attempt.Cancellation.Token;
        var interval = code.Interval;
        try
        {
            while (DateTimeOffset.UtcNow < attempt.State.ExpiresAt)
            {
                await Task.Delay(interval, token).ConfigureAwait(false);
                var result = await _discord.RedeemDeviceCodeAsync(applicationId, code.Secret, token).ConfigureAwait(false);
                if (result.Tokens is { } tokens)
                {
                    var user = await _discord.GetUserAsync(tokens.AccessToken, token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    _accounts.Update(userId, a => a with { ApplicationId = applicationId, Discord = user, Tokens = tokens });
                    _attempts.TryRemove(KeyValuePair.Create(userId, attempt));
                    _logger.LogInformation("Linked a Discord account for user {UserId}", userId);
                    Linked?.Invoke(this, userId);
                    return;
                }

                switch (result.Error)
                {
                    case "authorization_pending" or "unavailable":
                        break;
                    case "slow_down":
                        interval += TimeSpan.FromSeconds(5);
                        break;
                    default:
                        attempt.State = attempt.State with { Error = result.Error };
                        return;
                }
            }

            attempt.State = attempt.State with { Error = "expired_token" };
        }
        catch (OperationCanceledException)
        {
            // Replaced by a newer attempt, or the server is stopping.
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Linking a Discord account failed for user {UserId}", userId);
            attempt.State = attempt.State with { Error = "server_error" };
        }
    }

    private sealed class Attempt(PendingLink state)
    {
        public PendingLink State { get; set; } = state;

        public CancellationTokenSource Cancellation { get; } = new();
    }
}
