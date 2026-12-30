# Contributing

Bug reports, ideas and pull requests are welcome. For larger changes, please open an issue first.

## Build and test

You need the [.NET 10 SDK](https://dotnet.microsoft.com/download).

```bash
dotnet test
```

```bash
scripts/package.sh 1.0.0
```

No .NET installed? Docker works too:

```bash
docker run --rm -v "$PWD":/src -w /src mcr.microsoft.com/dotnet/sdk:10.0 dotnet test
```

## Try it on a server

1. Copy `Jellyfin.Plugin.DiscordPresence.dll` from `src/Jellyfin.Plugin.DiscordPresence/bin/Debug/net10.0` to a folder named `Discord Presence_1.0.0.0` in the server's `plugins` folder.
2. Restart Jellyfin.
3. To log every card that is sent, set `"Jellyfin.Plugin.DiscordPresence": "Debug"` under `Serilog.MinimumLevel.Override` in `logging.json`.

## Code layout

| Folder | Contents |
|---|---|
| `Media` | Reads the playing item and finds its poster |
| `Presence` | Decides what to show, builds the card and keeps Discord in sync |
| `Discord` | The Discord API client |
| `Accounts` | Linking and storing accounts |
| `Api`, `Web` | Settings pages and the API behind them |

## Release

1. Rename the `Unreleased` section in `CHANGELOG.md` to the new version, for example `[1.1.0]`, and merge it to `main`.
2. Push the tag `v1.1.0`. The workflow tests, publishes the release and updates `manifest.json`.
