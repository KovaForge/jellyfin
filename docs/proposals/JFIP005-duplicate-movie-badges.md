# JFIP005: Duplicate movie badges

- **Status:** Implemented
- **Upstream baseline:** Jellyfin `v12.4`, `release-12.z` at `e60484a1ce` (merge base)
- **Commits:** `cf51faad7c`

## Summary

When a library holds several copies of one movie, show on each poster what makes that copy different.

## Behaviour

A small badge in the top-right corner shows the edition, resolution, HDR format, codec, audio, container, part or file size. Set `JELLYFIN_DUPLICATE_MOVIE_BADGES=false` to turn it off.

## Design

`DuplicateMovieBadgeService` builds a badge map on demand and invalidates it when the library changes. The badge text is part of the image cache key and image tag, so clients fetch a new poster when a badge changes.

## Evidence

`DuplicateMovieBadgeServiceTests`.

## Upstream compatibility

Adds an optional dependency to `ImageProcessor` and one field to `ImageProcessingOptions`.

## Limits

Applies to movie primary images only. The first poster request after a library change rebuilds the map.
