using Jellyfin.Plugin.DiscordPresence.Configuration;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Common.Plugins;
using MediaBrowser.Model.Plugins;
using MediaBrowser.Model.Serialization;

namespace Jellyfin.Plugin.DiscordPresence;

/// <summary>Plugin entry point.</summary>
public sealed class Plugin : BasePlugin<PluginConfiguration>, IHasWebPages
{
    /// <summary>Project page, also sent to Discord as part of the user agent.</summary>
    public const string ProjectUrl = "https://github.com/phucdtt22-work/jellyfin-discord-presence";

    /// <summary>Initializes a new instance of the <see cref="Plugin"/> class.</summary>
    /// <param name="applicationPaths">Server paths.</param>
    /// <param name="xmlSerializer">Configuration serializer.</param>
    public Plugin(IApplicationPaths applicationPaths, IXmlSerializer xmlSerializer)
        : base(applicationPaths, xmlSerializer)
    {
        Instance = this;
    }

    /// <summary>Gets the running plugin instance.</summary>
    public static Plugin? Instance { get; private set; }

    /// <inheritdoc />
    public override string Name => "Discord Presence";

    /// <inheritdoc />
    public override string Description => "Shows what you watch and listen to on your Discord profile.";

    /// <inheritdoc />
    public override Guid Id => Guid.Parse("06d68cb5-ea1f-4f54-945a-b1a818ff5407");

    /// <inheritdoc />
    public IEnumerable<PluginPageInfo> GetPages() =>
    [
        new PluginPageInfo
        {
            Name = Name,
            EmbeddedResourcePath = GetType().Namespace + ".Web.admin.html",
        },
    ];
}
