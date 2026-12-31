# JFIP011: Later collection sync

- **Status:** Implemented outside this repository; to be superseded by JFIP012
- **Upstream baseline:** Jellyfin `v12.4`, `release-12.z` at `e60484a1ce` (merge base)
- **Commits:** None in this repository

## Summary

Show titles saved in Later, a separate personal save-for-later app, inside Jellyfin.

## Behaviour

A scheduled connector matches active movie and TV entries in Later against the library and keeps a collection named **Later** equal to the matches.

## Design

The generator is not in this repository. It was confirmed in the Later app's own connector, which calls `POST /Collections` and `/Collections/{id}/Items` with an API key every six hours. The folder task in JFIP003 does not create it: there is no matching folder.

It matches by an IMDb or TMDb link first, then by normalised title and year.

## Evidence

The connector source, its scheduled runs and the collection's creation time agree. The connector has its own unit tests.

## Upstream compatibility

None. It uses the public API only.

## Limits

- Titles that are not in the library are dropped, so most of the list can be invisible in Jellyfin.
- The collection is shared by every profile that can see its contents.
- The generic name matched an unrelated TMDb collection, which gave it the wrong artwork and overview.

JFIP012 replaces this presentation.
