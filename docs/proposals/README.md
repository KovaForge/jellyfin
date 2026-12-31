# KovaForge Jellyfin improvement proposals

Each JFIP describes one coherent difference between this fork and [jellyfin/jellyfin](https://github.com/jellyfin/jellyfin). Follow-up fixes belong to the proposal they fix. Numbers are never reused.

| JFIP | Title | Status |
| --- | --- | --- |
| [001](JFIP001-docker-packaging-and-build-identification.md) | Docker packaging and build identification | Implemented |
| [002](JFIP002-plex-history-migration.md) | Plex history migration | Implemented |
| [003](JFIP003-folder-driven-collections.md) | Folder-driven collections | Implemented |
| [004](JFIP004-one-tap-quick-connect.md) | One-tap Quick Connect approval and webhooks | Implemented |
| [005](JFIP005-duplicate-movie-badges.md) | Duplicate movie badges | Implemented |
| [006](JFIP006-host-blending.md) | Host Blending | Implemented |
| [007](JFIP007-image-and-runtime-performance.md) | Image and runtime performance | Implemented |
| [008](JFIP008-tv-franchise-view.md) | TV Franchise view | Implemented |
| [009](JFIP009-kids-mode.md) | Kids mode | Implemented |
| [010](JFIP010-quick-profile-switching.md) | Quick profile switching | Implemented |
| [011](JFIP011-later-collection-sync.md) | Later collection sync | Implemented outside this repository |
| [012](JFIP012-later-watchlist.md) | Later Watchlist with library availability | Implemented |

Commit `1701456b40` added the fork changelog and has no proposal of its own.

## Upstream baseline

- Fork branch: `kovaforge-12.z`. Upstream branch: `release-12.z`.
- Merge base: `e60484a1ce`, which is 44 commits after `v12.4`. `v12.4` was the newest 12.x release when this audit was made.
- Before the merge described below, the fork had 22 commits of its own at `c1a855478b`, and upstream had 5 that the fork lacked.

### The five upstream commits

| Commit | Change | Effect on the fork |
| --- | --- | --- |
| `d44cf5c864` | Closes bypasses in SVG data URI validation | Security fix that the fork needs. The fork changes `SkiaEncoder`, not the validator. |
| `7ab4b81f45` | Disables autoscale for uploaded VideoToolbox frames | macOS hosts only. The fork does not change `EncodingHelper`. |
| `a29c6c18f4` | Merge of `7ab4b81f45` | None |
| `771691e58e` | Merge of `d44cf5c864` | None |
| `c6cdad952b` | Publishes `StopEncodingProcess` in the OpenAPI spec | Client SDKs only. The fork does not change this controller. |

They merged with no conflicts and touch no file that the fork changes. No fork difference was absorbed: none of the fork's features exist upstream at this point. The merge is its own commit, separate from the proposals and from any feature.

## Adding a proposal

Use the next number, set the status to **Proposed**, and state the upstream baseline. Change the status to **Implemented** in the change that ships it. Do not include names, addresses, paths or accounts from a real installation.
