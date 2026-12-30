# Security

Please report problems privately through [GitHub security advisories](https://github.com/phucdtt22-work/jellyfin-discord-presence/security/advisories/new). Only the latest release receives fixes.

## What the plugin stores

`Jellyfin.Plugin.DiscordPresence.accounts.json` in the server's `plugins/configurations` folder holds each linked user's settings and Discord OAuth2 tokens.

- The tokens are encrypted with AES-256-GCM. The random key is in `discord-presence.key` in the server's `data` folder.
- A copy of the accounts file alone does not reveal the tokens. Anyone with both files, or with control of the server, can still read them.
- On Linux and macOS, only the account that runs Jellyfin can read the two files. On Windows they inherit their folder's permissions.
- If the key is lost, settings are kept and users have to connect Discord again.
- Version 1.0.0 did not encrypt tokens. Updating encrypts them, but older backups can still contain readable ones.
- The API never returns tokens, and the plugin never logs them.

## What the tokens can do

Discord has no permission just for setting an activity. The plugin asks for `sdk.social_layer_presence`, which also covers the friends list. The plugin does not read it.

To revoke access, disconnect in the plugin or remove the app under **Discord → Settings → Authorized Apps**.

## The script in Jellyfin's web page

To show its link in the user menu, the plugin adds one script tag to Jellyfin's web page while it is being sent. The script comes from your own server, contains no user data and makes no requests. Turn it off with **Show in the user menu** in the plugin settings.
