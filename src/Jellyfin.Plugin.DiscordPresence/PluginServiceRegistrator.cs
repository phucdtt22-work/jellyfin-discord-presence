using Jellyfin.Plugin.DiscordPresence.Accounts;
using Jellyfin.Plugin.DiscordPresence.Discord;
using Jellyfin.Plugin.DiscordPresence.Media;
using Jellyfin.Plugin.DiscordPresence.Presence;
using Jellyfin.Plugin.DiscordPresence.Web;
using MediaBrowser.Common.Configuration;
using MediaBrowser.Controller;
using MediaBrowser.Controller.Plugins;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.DependencyInjection;

namespace Jellyfin.Plugin.DiscordPresence;

/// <summary>Registers the plugin's services with the server.</summary>
public sealed class PluginServiceRegistrator : IPluginServiceRegistrator
{
    /// <inheritdoc />
    public void RegisterServices(IServiceCollection serviceCollection, IServerApplicationHost applicationHost)
    {
        serviceCollection.AddSingleton<IDiscordClient, DiscordClient>();
        serviceCollection.AddSingleton<IAccountStore>(sp =>
        {
            var paths = sp.GetRequiredService<IApplicationPaths>();
            return new AccountStore(
                Path.Combine(paths.PluginConfigurationsPath, "Jellyfin.Plugin.DiscordPresence.accounts.json"),
                new TokenProtector(Path.Combine(paths.DataPath, "discord-presence.key")));
        });
        serviceCollection.AddSingleton<LinkService>();
        serviceCollection.AddSingleton<SnapshotFactory>();
        serviceCollection.AddSingleton<ArtworkResolver>();
        serviceCollection.AddSingleton<PresenceManager>();
        serviceCollection.AddSingleton<IStartupFilter>(new MenuScriptFilter(
            () => Plugin.Instance?.Configuration is { ShowMenuLink: true } configuration && configuration.GetApplicationId() is not null));
        serviceCollection.AddHostedService(sp => sp.GetRequiredService<PresenceManager>());
    }
}
