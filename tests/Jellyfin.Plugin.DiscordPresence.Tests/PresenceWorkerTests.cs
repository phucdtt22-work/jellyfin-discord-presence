using Jellyfin.Plugin.DiscordPresence.Accounts;
using Jellyfin.Plugin.DiscordPresence.Discord;
using Jellyfin.Plugin.DiscordPresence.Presence;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jellyfin.Plugin.DiscordPresence.Tests;

public sealed class PresenceWorkerTests : IAsyncDisposable
{
    private static readonly PresenceTimings _fast = new()
    {
        Debounce = TimeSpan.FromMilliseconds(60),
        Window = TimeSpan.FromMilliseconds(600),
        Backoff = TimeSpan.FromMilliseconds(20),
    };

    private readonly Guid _user = Guid.NewGuid();
    private readonly FakeDiscord _discord = new();
    private readonly string _directory = Directory.CreateTempSubdirectory().FullName;
    private readonly AccountStore _accounts;
    private PresenceWorker? _worker;

    public PresenceWorkerTests()
    {
        _accounts = new AccountStore(Path.Combine(_directory, "accounts.json"), new TokenProtector(Path.Combine(_directory, "key")));
        Link(DateTimeOffset.UtcNow.AddDays(7));
    }

    public async ValueTask DisposeAsync()
    {
        if (_worker is not null)
        {
            await _worker.DisposeAsync();
        }

        Directory.Delete(_directory, true);
    }

    [Fact]
    public async Task Burst_SendsOnlyTheLatestActivity()
    {
        var worker = Start();
        worker.Set(Named("a"));
        worker.Set(Named("b"));
        worker.Set(Named("c"));
        await Until(() => !_discord.Shown.IsEmpty);
        await Task.Delay(150);
        Assert.Equal("c", Assert.Single(_discord.Shown).Activity.Details);
    }

    [Fact]
    public async Task UnchangedActivity_IsNotSentAgain()
    {
        var worker = Start();
        worker.Set(Named("a"));
        await Until(() => !_discord.Shown.IsEmpty);
        worker.Set(Named("a"));
        await Task.Delay(200);
        Assert.Single(_discord.Shown);
    }

    [Fact]
    public async Task Clear_DeletesTheSession()
    {
        var worker = Start();
        worker.Set(Named("a"));
        await Until(() => !_discord.Shown.IsEmpty);
        worker.Set(null);
        await Until(() => !_discord.Cleared.IsEmpty);
        Assert.Equal("session", Assert.Single(_discord.Cleared));
    }

    [Fact]
    public async Task Stop_DeletesTheSession()
    {
        var worker = Start();
        worker.Set(Named("a"));
        await Until(() => !_discord.Shown.IsEmpty);
        _worker = null;
        await worker.DisposeAsync();
        Assert.Single(_discord.Cleared);
    }

    [Fact]
    public async Task Budget_IsRespectedAndTheLastActivityWins()
    {
        var worker = Start(_fast with { Debounce = TimeSpan.Zero, UpdatesPerWindow = 2 });
        for (var i = 0; i < 6; i++)
        {
            worker.Set(Named("track " + i));
            await Task.Delay(40);
        }

        Assert.Equal(2, _discord.Shown.Count);
        await Until(() => _discord.Shown.Count == 3);
        Assert.Equal("track 5", _discord.Shown.Last().Activity.Details);
    }

    [Fact]
    public async Task KeepAlive_RefreshesTheSameSession()
    {
        Start(_fast with { KeepAlive = TimeSpan.FromMilliseconds(100) }).Set(Named("a"));
        await Until(() => _discord.Shown.Count >= 2);
        Assert.Equal([null, "session"], _discord.Shown.Take(2).Select(s => s.Session));
    }

    [Fact]
    public async Task ExpiredSession_IsReplaced()
    {
        _discord.Next.Enqueue(new PresenceResult(DiscordStatus.Ok, "old"));
        _discord.Next.Enqueue(new PresenceResult(DiscordStatus.UnknownSession, "old"));
        var worker = Start();
        worker.Set(Named("a"));
        await Until(() => _discord.Shown.Count == 1);
        worker.Set(Named("b"));
        await Until(() => _discord.Shown.Count == 3);
        Assert.Equal([null, "old", null], _discord.Shown.Select(s => s.Session));
    }

    [Fact]
    public async Task RejectedCard_IsRetriedWithoutLinksThenDropped()
    {
        _discord.Next.Enqueue(new PresenceResult(DiscordStatus.Rejected));
        _discord.Next.Enqueue(new PresenceResult(DiscordStatus.Rejected));
        var worker = Start();
        worker.Set(Named("a") with { DetailsUrl = "https://example.com" });
        await Until(() => _discord.Shown.Count == 2);
        Assert.Null(_discord.Shown.Last().Activity.DetailsUrl);
        worker.Set(Named("a") with { DetailsUrl = "https://example.com" });
        await Task.Delay(200);
        Assert.Equal(2, _discord.Shown.Count);
    }

    [Fact]
    public async Task Failures_AreRetried()
    {
        _discord.Next.Enqueue(new PresenceResult(DiscordStatus.Unavailable));
        _discord.Next.Enqueue(new PresenceResult(DiscordStatus.RateLimited, null, TimeSpan.FromMilliseconds(30)));
        Start().Set(Named("a"));
        await Until(() => _discord.Shown.Count == 3);
    }

    [Fact]
    public async Task Unauthorized_RefreshesTheTokenOnce()
    {
        _discord.Next.Enqueue(new PresenceResult(DiscordStatus.Unauthorized));
        _discord.NextTokens.Enqueue(new TokenResult(new TokenPair("new", "r2", DateTimeOffset.UtcNow.AddDays(7)), null));
        Start().Set(Named("a"));
        await Until(() => _discord.Shown.Count == 2);
        Assert.Equal("new", _discord.Shown.Last().Access);
        Assert.Equal("r2", _accounts.Get(_user).Tokens!.RefreshToken);
    }

    [Fact]
    public async Task ExpiringToken_IsRefreshedFirst()
    {
        Link(DateTimeOffset.UtcNow.AddMinutes(5));
        _discord.NextTokens.Enqueue(new TokenResult(new TokenPair("new", "r2", DateTimeOffset.UtcNow.AddDays(7)), null));
        Start().Set(Named("a"));
        await Until(() => !_discord.Shown.IsEmpty);
        Assert.Equal("new", Assert.Single(_discord.Shown).Access);
    }

    [Fact]
    public async Task RevokedAccess_StopsSendingAndForgetsTheTokens()
    {
        _discord.Next.Enqueue(new PresenceResult(DiscordStatus.Unauthorized));
        var worker = Start();
        worker.Set(Named("a"));
        await Until(() => _accounts.Get(_user).Tokens is null);
        worker.Set(Named("b"));
        await Task.Delay(200);
        Assert.Single(_discord.Shown);
        Assert.NotNull(_accounts.Get(_user).Discord);
    }

    private static Activity Named(string details) => new() { ApplicationId = "1", Name = "Jellyfin", Details = details };

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; i < 500 && !condition(); i++)
        {
            await Task.Delay(10);
        }

        Assert.True(condition(), "Timed out");
    }

    private void Link(DateTimeOffset expires) => _accounts.Update(_user, a => a with
    {
        ApplicationId = "1",
        Discord = new DiscordUser("1", "Tester"),
        Tokens = new TokenPair("access", "refresh", expires),
    });

    private PresenceWorker Start(PresenceTimings? timings = null) =>
        _worker = new PresenceWorker(_user, _discord, _accounts, timings ?? _fast, NullLogger.Instance);
}
