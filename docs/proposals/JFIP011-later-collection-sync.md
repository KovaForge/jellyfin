# JFIP011: Later collection sync

- **Status:** Implemented outside this repository; to be superseded by JFIP012
- **Upstream baseline:** Jellyfin `v12.4`, `release-12.z` at `e60484a1ce` (merge base)
- **Commits:** None in this repository

## Summary

Show titles saved in Later, a separate personal save-for-later app, inside Jellyfin.

## Behaviour

A scheduled connector matches active movie and TV entries in Later against the library and keeps a collection named **Later** equal to the matches.

## Design

The generator is not in this repository. It is `apps/later/connector/jellyfin_sync.py` in the Later app, which calls `POST /Collections` and `/Collections/{id}/Items` with an API key. `later-jellyfin-sync.timer` in the same folder runs it every six hours. It is independent of the folder task in JFIP003.

It matches by an IMDb or TMDb link first, then by normalised title and year.

## Evidence

`sync_collection` in the connector creates and updates the collection, and `test_jellyfin_sync.py` covers the matching.

## Upstream compatibility

None. It uses the public API only.

## Limits

- Titles that are not in the library are dropped, so most of the list can be invisible in Jellyfin.
- The collection is shared by every profile that can see its contents.
- Jellyfin looks up collection metadata by name, so a generic name can receive the artwork and overview of an unrelated TMDb collection.

JFIP012 replaces this presentation.
