using Jellyfin.Plugin.DiscordPresence.Presence;

namespace Jellyfin.Plugin.DiscordPresence.Tests;

public class TemplateTests
{
    [Theory]
    [InlineData("{title}[ ({year})]", "Dune")]
    [InlineData("{title}[ by {artist}]", "Dune by Hans")]
    [InlineData("[{year} {artist}]{TITLE}", "Dune")]
    [InlineData("{unknown}x", "x")]
    [InlineData("open { brace", "open { brace")]
    [InlineData("open [ bracket", "open [ bracket")]
    [InlineData("a ] b", "a ] b")]
    [InlineData("", "")]
    public void Render(string template, string expected) =>
        Assert.Equal(expected, Template.Render(template, key => key switch { "title" => "Dune", "artist" => "Hans", _ => null }));

    [Fact]
    public void Render_KeepsBracketsThatComeFromTitles() =>
        Assert.Equal("[REC] {2}", Template.Render("{title}", _ => "[REC] {2}"));
}
