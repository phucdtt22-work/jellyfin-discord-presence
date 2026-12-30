# Changelog

This project follows [Semantic Versioning](https://semver.org).

## [Unreleased]

## [1.1.0]

- Discord Presence is now in Jellyfin's user menu, below Profile, and on the settings page. Administrators can turn this off
- Discord tokens are now encrypted. Existing connections are converted at the first start and keep working
- Backups made before this update can still contain unencrypted tokens

## [1.0.0]

First release, for Jellyfin 12.

- Cards for movies, TV shows, music, audiobooks and live TV, with posters, progress and a paused state
- Connect Discord with a short code. No user token or redirect URL needed
- Every server uses its own Discord application, with setup steps on the plugin page
- Links and buttons for IMDb, TMDB, MusicBrainz, Spotify and YouTube Music
- A settings page for every user, with a live preview, hidden libraries, ignored clients and text templates
