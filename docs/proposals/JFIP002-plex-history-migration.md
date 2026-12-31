# JFIP002: Plex history migration

- **Status:** Implemented
- **Upstream baseline:** Jellyfin `v12.4`, `release-12.z` at `e60484a1ce` (merge base)
- **Commits:** `9bb1d245ac`

## Summary

Move watched state, play counts, last-played dates and resume positions from one or more Plex databases into Jellyfin.

## Behaviour

- Supports a dry run and a JSON report of unmatched items.
- Merges several Plex servers: the highest play count wins, and the resume position comes from the most recent view.
- Matches by mapped path, unique filename, provider ID, then normalised title metadata.

## Design

A standalone Python tool in `tools/plex-migration/`. It snapshots each Plex database before reading it and writes only through the Jellyfin HTTP API, so the server has no Plex code.

## Evidence

`tools/plex-migration/test_migrate_plex_to_jellyfin.py`.

## Upstream compatibility

No server files changed, so there is no merge surface.

## Limits

One-off import, not a continuous sync. Collections and playlists are not migrated.
