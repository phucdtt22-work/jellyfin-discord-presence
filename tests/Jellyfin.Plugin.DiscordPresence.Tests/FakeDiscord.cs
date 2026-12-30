using System.Collections.Concurrent;
using Jellyfin.Plugin.DiscordPresence.Discord;

namespace Jellyfin.Plugin.DiscordPresence.Tests;

internal sealed class FakeDiscord : IDiscordClient
{
    public ConcurrentQueue<(string Access, Activity Activity, string? Session)> Shown { get; } = new();

    public ConcurrentQueue<string> Cleared { get; } = new();

    public ConcurrentQueue<PresenceResult> Next { get; } = new();

    public ConcurrentQueue<TokenResult> NextTokens { get; } = new();

    public Task<DeviceCode?> RequestDeviceCodeAsync(string applicationId, CancellationToken cancellationToken) =>
        Task.FromResult<DeviceCode?>(new DeviceCode("secret", "ABCD", "https://discord.com/activate", TimeSpan.FromSeconds(5), TimeSpan.FromMilliseconds(10)));

    public Task<TokenResult> RedeemDeviceCodeAsync(string applicationId, string deviceCode, CancellationToken cancellationToken) => Token();

    public Task<TokenResult> RefreshAsync(string applicationId, string refreshToken, CancellationToken cancellationToken) => Token();

    public Task RevokeAsync(string applicationId, string token, CancellationToken cancellationToken) => Task.CompletedTask;

    public Task<DiscordUser?> GetUserAsync(string accessToken, CancellationToken cancellationToken) =>
        Task.FromResult<DiscordUser?>(new DiscordUser("1", "Tester"));

    public Task<PresenceResult> SetActivityAsync(string accessToken, Activity activity, string? sessionToken, CancellationToken cancellationToken)
    {
        Shown.Enqueue((accessToken, activity, sessionToken));
        return Task.FromResult(Next.TryDequeue(out var r) ? r : new PresenceResult(DiscordStatus.Ok, sessionToken ?? "session"));
    }

    public Task<PresenceResult> ClearActivityAsync(string accessToken, string sessionToken, CancellationToken cancellationToken)
    {
        Cleared.Enqueue(sessionToken);
        return Task.FromResult(new PresenceResult(DiscordStatus.Ok));
    }

    private Task<TokenResult> Token() =>
        Task.FromResult(NextTokens.TryDequeue(out var r) ? r : new TokenResult(null, "invalid_grant"));
}
