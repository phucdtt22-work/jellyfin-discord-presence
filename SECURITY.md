# Security

Please report problems privately through [GitHub security advisories](https://github.com/phucdtt22-work/jellyfin-discord-presence/security/advisories/new). Only the latest release receives fixes.

## What the plugin stores

`Jellyfin.Plugin.DiscordPresence.accounts.json` in the server's `plugins/configurations` folder holds each linked user's settings and Discord OAuth2 tokens.

- The tokens are not encrypted. On Linux and macOS, only the account that runs Jellyfin can read the file. On Windows it inherits the folder's permissions.
- Anyone with access to that file, or to a backup of it, can use the tokens until they are revoked.
- The API never returns tokens, and the plugin never logs them.

## What the tokens can do

Discord has no permission just for setting an activity. The plugin asks for `sdk.social_layer_presence`, which also covers the friends list. The plugin does not read it.

To revoke access, disconnect in the plugin or remove the app under **Discord → Settings → Authorized Apps**.
