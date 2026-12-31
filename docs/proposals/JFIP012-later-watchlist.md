# JFIP012: Later Watchlist with library availability

- **Status:** Implemented
- **Upstream baseline:** Jellyfin `v12.4`, `release-12.z` at `c6cdad952b` (merged into the fork first, see the [index](README.md))
- **Supersedes:** the presentation in [JFIP011](JFIP011-later-collection-sync.md)

## Summary

Add a **Watchlist** entry that shows everything a profile has saved, including titles that are not in the library yet, and says what can be watched now.

## Why the collection is not enough

A collection can hold only library items. Saved titles that are missing from the library disappear, there is one list for every profile, and the generic name attracts the wrong artwork.

## Behaviour

- **Navigation:** a separate Watchlist view beside the libraries. It appears for a profile once that profile has a saved title.
- **Filters:** All, Movies and TV.
- **Availability:**

| Label | Meaning |
| --- | --- |
| Ready to watch | The movie is in the library, or every aired season of the series is |
| Some seasons available | The series is in the library, but a season is missing or the number of aired seasons is unknown |
| Not in library | No matching library item |

- **Play** is shown for library items when the profile is allowed to play media. A series starts at the next episode to watch.
- **Saving:** movie and series pages in the web client have a Watchlist button. Each profile has its own list.
- **Native apps** see the same view with the saved titles that are in the library. They cannot show titles that Jellyfin has no item for.

## Design

**Saved state is separate from availability.** This follows [Seerr](https://github.com/seerr-team/seerr/blob/develop/server/routes/watchlist.ts), which stores a watchlist entry per user, keyed by TMDb ID and media type, and [reads availability from the media server](https://docs.seerr.dev/using-seerr/settings/mediaserver/). Here, availability is worked out for each request and never stored.

**Storage.** One JSON file per profile under the server data folder, replaced atomically. There is no database migration, so upstream schema changes cannot conflict and rolling back leaves the database untouched.

**Matching.** A provider ID (TMDb, IMDb or TVDb) plus the media type. TMDb numbers movies and series separately, so the type is always part of the key. Only when a library item has none of these IDs does an exact match on title, year and type apply.

**Access.** Every match goes through the item's own visibility check, so library access, blocked tags and Kids mode decide what is returned. A saved title that exists but is not visible to the profile is left out completely. Reporting it as "Not in library" would be wrong, and naming it would leak it. The entry stays saved.

**External source.** `PUT /Watchlist/Sources/{source}` lets an administrator key replace one source's entries for one profile in a single step. It never touches entries saved in Jellyfin or by another source. Entries from a source are removed in that source.

**API**

| Request | Purpose |
| --- | --- |
| `GET /Watchlist` | The profile's list with availability |
| `POST /Watchlist/Items/{itemId}` | Save a library movie or series |
| `DELETE /Watchlist/Items/{entryId}` | Remove an entry saved in Jellyfin |
| `PUT /Watchlist/Sources/{source}` | Replace the entries of an external source (administrator) |

**Web client.** `deploy/watchlist.js` is added in the same way as the profile switcher and draws the full list on the Watchlist view's own page. If the script fails, the standard list of available titles remains.

## Moving from the collection

1. The connector sends every active Later title, matched or not, to the profile chosen in its settings.
2. A parity check confirms that every saved title is on the Watchlist and that every item in the generated collection is there as a library item.
3. Only then is the generated Later collection removed. It is chosen by its ID, not its name, every direct member is checked, and its contents are saved to a file first. Other collections are never touched. If the server has no Watchlist API, the connector keeps maintaining the collection, so a rollback restores the old behaviour.

## Out of scope

Requesting or downloading titles, a separate service, and season or episode level saves.

## Evidence

`WatchlistManagerTests` covers matching, availability, hidden items, per-profile storage and source replacement. `WatchlistControllerTests` covers the API and the view on a running server. `DtoServiceTests` pins the reported collection type: the view is reported as `folders`, because generated clients fail on a type they do not know. The connector has its own tests in the Later app.
