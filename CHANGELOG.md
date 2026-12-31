# Changelog

All notable changes in the KovaForge fork of Jellyfin are recorded here.

This changelog covers changes made by KovaForge on top of upstream Jellyfin. For upstream Jellyfin changes, see the [Jellyfin releases](https://github.com/jellyfin/jellyfin/releases).

## Unreleased

### Added

- A Watchlist view for each profile, showing saved movies and series as Ready to watch, Some seasons available or Not in library, with All, Movies and TV filters and a Play button. Movie and series pages in the web client have a button to save a title. Library access and Kids mode decide what appears.
- An API that lets a save-for-later app keep its titles on a profile's Watchlist, replacing the generated Later collection.
- Fork proposals (JFIPs) in `docs/proposals`, covering every existing change.
- A TV Franchise view beside TV Shows, showing collections that contain TV series, such as Star Trek.
- Quick profile switching from the Jellyfin Web user menu between Parents, Lionel and Khloe. Switching to Parents shows a Quick Connect code to authorise from the phone app.
- Kids mode profiles. Set a birth year in the user policy and Jellyfin automatically limits media to an age-suitable parental rating, progressing as the child gets older.

### Changed

- Merged upstream `release-12.z` through `c6cdad952b`, including a security fix for SVG data URI validation.

## 12.4.0-kovaforge - 2026-12-07

First KovaForge build, based on Jellyfin 12.4.

### Added

- A Docker build for the KovaForge fork, with an example Compose file and setup notes.
- A Plex migration tool that copies watched status, play counts, last-played dates and resume positions into Jellyfin. It supports dry runs, reports unmatched items, and can merge history from more than one Plex server.
- Folder-based collections. Movies stored in franchise folders can be grouped into Jellyfin collections automatically after a library scan, or manually from Scheduled Tasks.
- Better collection matching, including improved TMDb search and a fallback poster when TMDb does not provide one.
- One-tap Quick Connect approval at `/quickconnect`, designed for approving a TV sign-in from a phone without typing a code on the TV remote.
- Optional Quick Connect webhook alerts, including ntfy support, when a device asks to sign in.
- Duplicate movie badges. When the library contains more than one copy of a movie, each poster can show what differs, such as edition, resolution, HDR, codec, audio, container or file size.
- Host Blending settings that inspect the host computer and recommend suitable hardware acceleration, transcoding, image-processing and library-scan settings. The same tuning can run during first-time setup.
- Clear KovaForge build identification in the Dashboard, server information and `X-Jellyfin-Fork` response header.

### Changed

- Collections created from folders are sorted by release date.
- Collection display order is respected by the default client sorting options.
- Image sharpening uses SIMD where available, and the Docker build enables ReadyToRun compilation and Dynamic PGO.

### Fixed

- Public server information keeps the numeric `12.4.0` version required by Jellyfin clients and the Jellyfin SDK, while still identifying the KovaForge build elsewhere.
- Patched Dashboard files are re-hashed so browsers load the new build without needing a manual cache clear.
