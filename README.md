<p align="center">
  <img src="assets/banner.png" alt="Discord Presence for Jellyfin, with example cards for a movie, a paused episode and a song" width="820">
</p>

<p align="center">
  <a href="https://github.com/phucdtt22-work/jellyfin-discord-presence/releases/latest"><img src="https://img.shields.io/github/v/release/phucdtt22-work/jellyfin-discord-presence?color=5865f2" alt="Latest release"></a>
  <a href="https://github.com/phucdtt22-work/jellyfin-discord-presence/actions/workflows/ci.yml"><img src="https://github.com/phucdtt22-work/jellyfin-discord-presence/actions/workflows/ci.yml/badge.svg" alt="CI"></a>
  <img src="https://img.shields.io/badge/Jellyfin-12.x-00a4dc" alt="Jellyfin 12.x">
  <a href="LICENSE"><img src="https://img.shields.io/badge/license-GPL--3.0-blue" alt="GPL-3.0 license"></a>
</p>

<p align="center"><b>English</b> · <a href="README.vi.md">Tiếng Việt</a></p>

A Jellyfin plugin that shows what you watch and listen to on your Discord profile. It runs on the server, so it works with every client that reports playback, including phones and TVs. Discord does not have to be open anywhere.

## Features

- **Movies, TV shows, music, audiobooks and live TV**, each with its own layout
- **Posters and covers** that load even when your server is only reachable at home
- **Progress bar**, and a "paused for" timer while playback is paused
- **Links and buttons** for IMDb, TMDB, MusicBrainz, Spotify or YouTube Music
- **Settings for every user**: hide libraries, ignore clients, change the text and preview the result
- **In the user menu** of Jellyfin's web interface, below Profile
- **No user token**: you connect by confirming a short code on discord.com

## Install

1. In Jellyfin, open **Dashboard → Plugins → Repositories** and add:

   ```
   https://raw.githubusercontent.com/phucdtt22-work/jellyfin-discord-presence/main/manifest.json
   ```

2. Install **Discord Presence** from the catalog and restart Jellyfin.
3. [Create your own Discord application](#create-a-discord-application) and enter its ID under **Dashboard → Plugins → Discord Presence**.
4. Reload Jellyfin in your browser and select **Discord Presence** in the user menu, below **Profile**. You can also open `https://your-jellyfin-address/DiscordPresence`.
5. Select **Connect Discord** and confirm the code.

Play something, and it appears on your profile within a few seconds. Only the administrator does steps 1 to 3. Every user connects their own account from step 4 on.

If nothing shows up, turn on activity sharing in Discord under **Settings → Activity Privacy**.

<p align="center">
  <img src="assets/settings.jpg" alt="Settings page with sharing options and a live preview of the Discord card" width="820">
</p>

## Create a Discord application

Every server uses its own application, so nobody depends on someone else's. It takes about five minutes, once.

1. Create a team in the [Discord Developer Portal](https://discord.com/developers/teams).
2. Create an [application](https://discord.com/developers/applications) that belongs to the team. Users see its name when they connect.
3. Under **OAuth2**, turn on **Public Client** and save. A redirect URL is not needed.
4. Under **Discord Social SDK → Getting Started**, fill in the form and submit it.
5. Copy the **Application ID** from **General Information**.

The ID is public information. Never share the client secret or a bot token, and never enter them in the plugin.

## Customize the text

Each line of the card is a template. Text in square brackets disappears when a placeholder inside it is empty.

| Template | Result |
|---|---|
| `{title}[ ({year})]` | Big Buck Bunny (2008) |
| `[{episode} · ]{title}` | S01E01 · Earthfall |
| `{artist}[ · {album}]` | Nine Inch Nails · Ghosts I–IV |

Placeholders: `{title}` `{year}` `{genres}` `{series}` `{season}` `{episode}` `{artist}` `{artists}` `{album}` `{channel}` `{rating}` `{client}` `{device}`

## Server settings

Administrators find these under **Dashboard → Plugins → Discord Presence**.

| Setting | Default | Notes |
|---|---|---|
| Discord application ID | None | Required. See [above](#create-a-discord-application) |
| Activity name | `Jellyfin` | Shown after "Watching" or "Listening to" |
| Show in the user menu | On | Adds the link below Profile in the web interface |
| Posters and covers | Public services | Images from your own server need a public HTTPS address, which others can then see |

## Privacy and limits

- **Permissions:** Discord has no permission just for setting an activity. The one the plugin needs also covers your friends list, which the plugin does not read.
- **Tokens** stay on your Jellyfin server and are encrypted. The key is on the same server, so this does not protect against someone who controls it. See [SECURITY.md](SECURITY.md).
- **Menu link:** Jellyfin has no plugin API for its user menu, so the plugin adds a small script to the web page while it is being sent. It changes no files, and you can turn it off.
- **Posters** come from the metadata services enabled in Jellyfin, plus the Cover Art Archive for tagged music. Discord loads the images itself.
- **Your responsibility:** the server administrator owns the Discord application and is responsible for following Discord's terms.
- **Unofficial API:** the plugin uses Discord's OAuth2 sign-in and its headless sessions API. Discord does not document that API, so it may change or stop working.
- **Rate limit:** Discord accepts five updates in 20 seconds. When you skip quickly, only the latest item is sent.

## Troubleshooting

| Problem | Try this |
|---|---|
| "Discord did not issue a code" | Check that **Public Client** and the **Social SDK** are enabled for the application, and that it belongs to a team |
| "Sign in to Jellyfin first" | Sign in at exactly the same address, in the same browser |
| The Jellyfin logo instead of a poster | The item has no match in the metadata services. Use **Identify** in Jellyfin |
| No **Discord Presence** in the user menu | Check that the application ID is saved and **Show in the user menu** is on, then reload the page. Apps with their own interface do not show it, so use the address from step 4 |
| Two cards at once | Your client also updates Discord itself. Add its name under **Ignore these clients** |
| Buttons do nothing on your own profile | Discord may only make them work for other people |

Still stuck? [Open an issue](https://github.com/phucdtt22-work/jellyfin-discord-presence/issues/new/choose).

## Contributing

See [CONTRIBUTING.md](CONTRIBUTING.md) for how to build, test and release the plugin.

## Credits

Inspired by the [Navidrome Discord Rich Presence plugin](https://github.com/navidrome/discord-rich-presence-plugin). This project is not affiliated with Jellyfin or Discord.

Cards without a poster show the [Jellyfin logo](https://github.com/jellyfin/jellyfin-ux), licensed under CC BY-SA 4.0. Jellyfin and Discord are trademarks of their respective owners.

Licensed under the [GNU GPL v3](LICENSE).
