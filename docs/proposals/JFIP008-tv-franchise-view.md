# JFIP008: TV Franchise view

- **Status:** Implemented
- **Upstream baseline:** Jellyfin `v12.4`, `release-12.z` at `e60484a1ce` (merge base)
- **Commits:** `36240cdb27`, `16d25d107f`, `e815957724`, `4b14a8353c`, `c1a855478b`

## Summary

Give collections that contain TV series their own entry beside TV Shows.

## Behaviour

A **TV Franchise** view appears when a profile can see both a TV library and a collections library. It lists only collections that contain a series the profile can access.

## Design

A named user view with an internal `tvfranchise` collection type. Three follow-ups replaced slow per-collection checks with one series query and one collection query, and kept collection requests scoped to the view. The API reports the view as `boxsets`, because generated clients fail on an unknown collection type.

## Evidence

`UserViewBuilderTests`, and `DtoServiceTests` for the reported type.

## Upstream compatibility

Adds a value to `CollectionType` and a case to `UserViewManager`, `UserViewBuilder`, `ItemsController`, `DtoExtensions` and `DtoService`.

## Limits

The view appears even when no collection contains a series.
