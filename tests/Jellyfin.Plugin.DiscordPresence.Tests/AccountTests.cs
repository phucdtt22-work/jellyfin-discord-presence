using Jellyfin.Plugin.DiscordPresence.Accounts;
using Jellyfin.Plugin.DiscordPresence.Configuration;
using Jellyfin.Plugin.DiscordPresence.Discord;
using Jellyfin.Plugin.DiscordPresence.Media;
using Microsoft.Extensions.Logging.Abstractions;

namespace Jellyfin.Plugin.DiscordPresence.Tests;

public sealed class AccountTests : IDisposable
{
    private readonly string _directory = Directory.CreateTempSubdirectory().FullName;
    private readonly Guid _user = Guid.NewGuid();
    private readonly TokenPair _tokens = new("a", "r", DateTimeOffset.UnixEpoch);

    private string FilePath => Path.Combine(_directory, "accounts.json");

    private string KeyPath => Path.Combine(_directory, "data", "key");

    public void Dispose() => Directory.Delete(_directory, true);

    [Fact]
    public void Store_SurvivesARestart()
    {
        var library = Guid.NewGuid();
        OpenStore().Update(_user, a => a with
        {
            Settings = a.Settings with { ExcludedLibraries = [library], StatusLine = StatusLine.State },
            Tokens = new TokenPair("a", "r", DateTimeOffset.UnixEpoch),
        });
        var loaded = OpenStore().Get(_user);
        Assert.Equal("r", loaded.Tokens!.RefreshToken);
        Assert.Equal([library], loaded.Settings.ExcludedLibraries);
        Assert.Equal(StatusLine.State, loaded.Settings.StatusLine);
    }

    [Fact]
    public void Store_IsPrivate()
    {
        if (OperatingSystem.IsWindows())
        {
            return;
        }

        OpenStore().Update(_user, a => a);
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(FilePath));
        Assert.Equal(UnixFileMode.UserRead | UnixFileMode.UserWrite, File.GetUnixFileMode(KeyPath));
    }

    [Fact]
    public void Store_EncryptsTokensFromTheFirstVersion()
    {
        File.WriteAllText(FilePath, $$$"""
            [{"UserId":"{{{_user}}}","Settings":{"Enabled":false},"ApplicationId":"7","Discord":null,
              "Tokens":{"AccessToken":"plain-access","RefreshToken":"plain-refresh","ExpiresAt":"2026-12-30T00:00:00+00:00"}}]
            """);
        Assert.Equal("plain-refresh", OpenStore().Get(_user).Tokens!.RefreshToken);
        Assert.DoesNotContain("plain-", File.ReadAllText(FilePath), StringComparison.Ordinal);
        var reopened = OpenStore().Get(_user);
        Assert.Equal("plain-access", reopened.Tokens!.AccessToken);
        Assert.Equal("7", reopened.ApplicationId);
        Assert.False(reopened.Settings.Enabled);
    }

    [Fact]
    public void Store_KeepsSettingsWhenTheKeyIsLost()
    {
        OpenStore().Update(_user, a => a with { Settings = a.Settings with { Enabled = false }, Tokens = _tokens });
        File.Delete(KeyPath);
        var account = OpenStore().Get(_user);
        Assert.Null(account.Tokens);
        Assert.False(account.Settings.Enabled);
    }

    [Fact]
    public void Protector_RejectsAnotherUserAndChangedText()
    {
        var protector = new TokenProtector(KeyPath);
        var text = protector.Protect(_user, _tokens);
        Assert.Equal(_tokens, protector.Unprotect(_user, text));
        Assert.NotEqual(text, protector.Protect(_user, _tokens));
        Assert.Null(protector.Unprotect(Guid.NewGuid(), text));
        Assert.Null(protector.Unprotect(_user, text[..20] + (text[20] == 'A' ? 'B' : 'A') + text[21..]));
        Assert.Null(protector.Unprotect(_user, "v1:AAAA"));
        Assert.Null(protector.Unprotect(_user, "nonsense"));
    }

    [Fact]
    public void Store_KeepsADamagedFile()
    {
        File.WriteAllText(FilePath, "{ nope");
        Assert.Empty(OpenStore().GetAll());
        Assert.True(File.Exists(FilePath + ".corrupt"));
    }

    [Fact]
    public void Settings_FromThePageAreMadeSafe()
    {
        var s = new UserSettings
        {
            ClearPausedAfterMinutes = -5,
            StatusLine = (StatusLine)9,
            Movie = new LineTemplates(" ", "x"),
            Music = new LineTemplates(new string('x', 999), null!),
            ExcludedLibraries = null!,
        }.Normalize();
        Assert.Equal(0, s.ClearPausedAfterMinutes);
        Assert.Equal(StatusLine.Details, s.StatusLine);
        Assert.Equal(new UserSettings().Movie, s.Movie);
        Assert.Equal(UserSettings.MaxTemplateLength, s.Music.Details.Length);
        Assert.Equal(string.Empty, s.Music.State);
        Assert.Empty(s.ExcludedLibraries);
    }

    [Fact]
    public async Task Link_WaitsForConfirmation()
    {
        var discord = new FakeDiscord();
        discord.NextTokens.Enqueue(new TokenResult(null, "authorization_pending"));
        discord.NextTokens.Enqueue(new TokenResult(new TokenPair("a", "r", DateTimeOffset.UtcNow.AddDays(7)), null));
        var store = OpenStore();
        using var links = new LinkService(discord, store, NullLogger<LinkService>.Instance);
        var linked = new TaskCompletionSource<Guid>();
        links.Linked += (_, id) => linked.SetResult(id);

        Assert.Equal("ABCD", (await links.StartAsync(_user, "7", CancellationToken.None))!.UserCode);
        Assert.Equal(_user, await linked.Task.WaitAsync(TimeSpan.FromSeconds(5)));
        Assert.Equal("7", store.Get(_user).ApplicationId);
        Assert.Equal("Tester", store.Get(_user).Discord!.Name);
        Assert.Null(links.GetPending(_user));
    }

    [Fact]
    public async Task Link_ReportsARefusal()
    {
        var discord = new FakeDiscord();
        discord.NextTokens.Enqueue(new TokenResult(null, "access_denied"));
        using var links = new LinkService(discord, OpenStore(), NullLogger<LinkService>.Instance);
        await links.StartAsync(_user, "7", CancellationToken.None);
        for (var i = 0; i < 300 && links.GetPending(_user)?.Error is null; i++)
        {
            await Task.Delay(10);
        }

        Assert.Equal("access_denied", links.GetPending(_user)!.Error);
    }

    [Theory]
    [InlineData("http://coverartarchive.org/a.jpg", "https://coverartarchive.org/a.jpg")]
    [InlineData("https://example.com/a.jpg", "https://example.com/a.jpg")]
    [InlineData("http://example.com/a.jpg", null)]
    [InlineData("nonsense", null)]
    public void Artwork_IsAlwaysHttps(string url, string? expected) => Assert.Equal(expected, ArtworkResolver.Secure(url));

    [Fact]
    public void Artwork_UsesASmallTmdbSize() =>
        Assert.Equal("https://image.tmdb.org/t/p/w500/a.jpg", ArtworkResolver.Shrink("https://image.tmdb.org/t/p/original/a.jpg"));

    [Theory]
    [InlineData("", null)]
    [InlineData("abc", null)]
    [InlineData(" 123456789012345678 ", "123456789012345678")]
    public void ApplicationId_MustBeValid(string value, string? expected) =>
        Assert.Equal(expected, new PluginConfiguration { ApplicationId = value }.GetApplicationId());

    private AccountStore OpenStore() => new(FilePath, new TokenProtector(KeyPath));
}
