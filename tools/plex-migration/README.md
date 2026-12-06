# Plex-to-Jellyfin Play History & Resume Position Migrator

Migrates per-user watched state (`Played`, `PlayCount`, `LastPlayedDate`) and in-progress resume timestamps (`PlaybackPositionTicks`) from one or more Plex SQLite databases into Jellyfin via the Jellyfin HTTP API.

## Features
- **Safe read-only snapshotting:** Copies each Plex `com.plexapp.plugins.library.db` along with `-wal` and `-shm` sibling files into a temporary directory before opening SQLite, so live Plex servers are never locked or modified.
- **Multi-server merge:** Pass `--plex-db` multiple times (`LABEL=PATH`) to merge history from multiple Plex servers; `PlayCount` takes the maximum and `PlaybackPositionTicks` comes from the most recent `last_viewed_at`.
- **4-tier matching:** Matches items by exact/case-insensitive path (`--path-map` / `--path-map-file`), unique filename, external provider ID (`Imdb`, `Tmdb`, `Tvdb`), or normalized series/title metadata (recovering legacy `com.plexapp.agents.thetvdb://` entries via `metadata_item_views`).
- **Dry-run & JSON report:** Inspects match rates and reports any unmatched items that still exist on disk before applying changes.

## 1. Snapshot the Plex Database(s)

Common locations for `com.plexapp.plugins.library.db` (always copy `-wal` and `-shm` alongside it if present):
- **Linux package:** `/var/lib/plexmediaserver/Library/Application Support/Plex Media Server/Plug-in Support/Databases/`
- **Docker (`linuxserver/plex` or `plexinc/pms-docker`):** `<config>/Library/Application Support/Plex Media Server/Plug-in Support/Databases/`
- **Synology DSM:** `/volume1/PlexMediaServer/AppData/Plex Media Server/Plug-in Support/Databases/` (volume number may vary)

Example snapshot copy:

```bash
mkdir -p /tmp/plex-snapshot
cp -p "/var/lib/plexmediaserver/Library/Application Support/Plex Media Server/Plug-in Support/Databases/com.plexapp.plugins.library.db"* /tmp/plex-snapshot/
```

## 2. Recommended Jellyfin Library Settings (SMB / NFS)

Before running the initial Jellyfin library scan over network shares:
- Disable **Enable real time monitoring** (SMB/NFS does not reliably emit inotify events).
- Optionally disable **Chapter image extraction** and **Trickplay image extraction** during the initial scan so probing completes quickly.
- Wait until the `Scan Media Library` task reaches `Idle` before migrating play state.

## 3. Dry Run

```bash
python3 tools/plex-migration/migrate_plex_to_jellyfin.py \
  --jellyfin-url http://127.0.0.1:8096 \
  --jellyfin-user alice \
  --plex-user alice \
  --password-file ~/.jellyfin-pass \
  --plex-db primary=/tmp/plex-snapshot/com.plexapp.plugins.library.db \
  --path-map "/volume1/Movies/=/media/movies/" \
  --path-map "/volume1/TV/=/media/tv/" \
  --host-path-map "/media/=/mnt/nas/" \
  --dry-run \
  --report-path /tmp/dry-run.json
```

To merge two Plex servers and use an admin API key instead of a password:

```bash
python3 tools/plex-migration/migrate_plex_to_jellyfin.py \
  --jellyfin-url http://127.0.0.1:8096 \
  --jellyfin-user alice \
  --api-key "$JELLYFIN_API_KEY" \
  --plex-db nas=/tmp/plex-nas/com.plexapp.plugins.library.db \
  --plex-db pc=/tmp/plex-pc/com.plexapp.plugins.library.db \
  --path-map-file path-map.json \
  --dry-run
```

## 4. Apply Migration

Remove `--dry-run` once `unmatched_summary.existing_on_disk` in the report is satisfactory:

```bash
python3 tools/plex-migration/migrate_plex_to_jellyfin.py \
  --jellyfin-url http://127.0.0.1:8096 \
  --jellyfin-user alice \
  --password-file ~/.jellyfin-pass \
  --plex-db primary=/tmp/plex-snapshot/com.plexapp.plugins.library.db \
  --path-map-file path-map.json \
  --report-path migration-report.json
```

Remove temporary Plex DB snapshots when finished.

## Tests

```bash
python3 -m unittest discover -s tools/plex-migration -v
```
