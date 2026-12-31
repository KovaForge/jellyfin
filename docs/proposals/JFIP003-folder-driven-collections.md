# JFIP003: Folder-driven collections

- **Status:** Implemented
- **Upstream baseline:** Jellyfin `v12.4`, `release-12.z` at `e60484a1ce` (merge base)
- **Commits:** `bb967c4c3d`, `c6478cba12`, `06ace0ea4c`, and the compare-before-write part of `7fd0967629`

## Summary

Turn franchise folders into Jellyfin collections, with better matching, artwork and ordering.

## Behaviour

- Each immediate subfolder of a path in `JELLYFIN_FOLDER_COLLECTION_PATHS` becomes a collection with the folder's name.
- Runs after a library scan and as the scheduled task **Sync Folder Collections**.
- A TMDb collection search retries with suffixes such as "(film series)" removed. If no poster is found, the earliest movie's artwork is copied.
- Collections open in release order even when a client asks for its default sort.

## Design

`FolderCollectionPostScanTask` only adds missing movies. A later change made it compare before writing, so an unchanged scan does not rewrite collections. `RequestHelpers.ResolveBoxSetOrderBy` replaces a request sorted only by folder, name or sort name, all ascending, because clients send that as their default. A user who picks ascending name order in such a collection therefore still gets release order. Every other sort is kept.

## Evidence

`RequestHelpersTests` covers ordering. The post-scan task and the TMDb fallback have no dedicated tests.

## Upstream compatibility

Touches `ItemsController`, `BoxSet` and `TmdbBoxSetProvider`. These are the likely conflict points.

## Limits

The task never removes a movie from a collection. As upstream does, the provider accepts the first TMDb search result, so a collection with a generic name can receive unrelated artwork and overview (see JFIP011).
