using Jellyfin.Plugin.DiscordPresence.Accounts;
using Jellyfin.Plugin.DiscordPresence.Discord;
using Jellyfin.Plugin.DiscordPresence.Media;
using Jellyfin.Plugin.DiscordPresence.Presence;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.DiscordPresence;

/// <summary>Registers the plugin's services with the server.</summary>
public sealed class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<IDiscordClient, DiscordClient>();
        serviceCollection.AddSingleton<IAccountStore>(sp => new AccountStore(
            Path.Combine(
                sp.GetRequiredService<IApplicationPaths>().PluginConfigurationsPath,
                "Jellyfin.Plugin.DiscordPresence.accounts.json")));
        serviceCollection.AddSingleton<LinkService>();
        serviceCollection.AddSingleton<SnapshotFactory>();
        serviceCollection.AddSingleton<ArtworkResolver>();
        serviceCollection.AddSingleton<PresenceManager>();
        serviceCollection.AddHostedService(sp => sp.GetRequiredService<PresenceManager>());
    }
}
