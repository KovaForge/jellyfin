# KovaForge Jellyfin Docker Build

Builds and runs the `KovaForge/jellyfin` server fork (`12.4.0-kovaforge`, package name `kovaforge`) on top of the upstream `jellyfin/jellyfin:12.4` runtime image (preserving `jellyfin-web` and `jellyfin-ffmpeg`).

## Build

From the repository root:

```bash
GIT_COMMIT=$(git rev-parse --short HEAD)
docker build \
  -f deploy/docker/Dockerfile \
  --build-arg GIT_COMMIT="$GIT_COMMIT" \
  -t kovaforge-jellyfin:12.4-kovaforge \
  .
```

If building with Podman, pass `--format docker`:

```bash
podman build \
  --format docker \
  -f deploy/docker/Dockerfile \
  --build-arg GIT_COMMIT="$GIT_COMMIT" \
  -t kovaforge-jellyfin:12.4-kovaforge \
  .
```

## Run

Copy `docker-compose.example.yml` to `docker-compose.yml`, create `./config` and `./cache`, and set environment variables (or a `.env` file) as needed:

```bash
cp deploy/docker/docker-compose.example.yml docker-compose.yml
mkdir -p config cache
PUID=$(id -u) PGID=$(id -g) MEDIA_DIR=/path/to/media TZ=UTC docker compose up -d
```

Verify the deployed fork version via `/System/Info/Public`:

```bash
curl -fsS http://127.0.0.1:8096/System/Info/Public
```

It reports numeric `"Version":"12.4.0"` for `@jellyfin/sdk` / web client compatibility, while:
- `X-Jellyfin-Fork` HTTP response header reports `KovaForge/12.4.0-kovaforge`
- **Dashboard → Server → Build Version** displays `12.4-kovaforge (<git-sha>)` (the patched Dashboard chunk is re-hashed and referenced from `runtime.bundle.js` and `index.html` so existing browsers pick up new builds automatically without clearing cache)
- Authenticated `GET /System/Info` reports `"PackageName":"kovaforge"`
- `/jellyfin/jellyfin --version` reports `12.4.0-kovaforge`

## Folder-Based Film Series (Collections)

To automatically group movies in franchise folders into Jellyfin Collections on every library scan (or manually via **Dashboard → Scheduled Tasks → Sync Folder Collections**), set `JELLYFIN_FOLDER_COLLECTION_PATHS` to one or more colon- or semicolon-separated root paths inside the container:

```yaml
environment:
  - JELLYFIN_FOLDER_COLLECTION_PATHS=/media/film-series
```

Each immediate subdirectory under a configured root becomes a Jellyfin Collection (`BoxSet`) with its exact folder name, sorted by release date.

## One-Tap Quick Connect & Webhook Alerts

For TV clients (such as Apple TV **Swiftfin**) where typing passwords or 6-digit codes on a remote is inconvenient:

- **One-Tap Approval Page (`/quickconnect`):** Open `<server-url>/quickconnect` on your phone (bookmarkable to Home Screen; reuses your existing Jellyfin Web login in that browser or saves a one-time sign-in). Whenever you select **Quick Connect** on the TV, the pending request appears automatically with **Approve** and **Deny** buttons. Deep links such as `/quickconnect?code=123456` highlight the matching request.
- **Pending Requests API:**
  - `GET /QuickConnect/Pending` *(authenticated)* — returns active unauthenticated requests (`code`, `deviceName`, `appName`, `appVersion`, `dateAdded`, without `secret`).
  - `DELETE /QuickConnect/Pending/{code}` *(authenticated)* — cancels a pending unauthenticated request.
- **Optional Push Notification Webhook:** Set `JELLYFIN_QUICKCONNECT_WEBHOOK_URL` to receive an instant alert whenever a device calls `POST /QuickConnect/Initiate`:
  - `JELLYFIN_QUICKCONNECT_WEBHOOK_URL` — target `http://` or `https://` webhook URL (for example, an `ntfy` topic URL or JSON webhook endpoint).
  - `JELLYFIN_QUICKCONNECT_WEBHOOK_FORMAT` — `json` or `ntfy` (auto-detects `ntfy` when the webhook host contains `ntfy`, otherwise `json`).
  - `JELLYFIN_QUICKCONNECT_WEBHOOK_TOKEN` — optional Bearer token sent as `Authorization: Bearer <token>`.
  - `JELLYFIN_QUICKCONNECT_PUBLIC_URL` — optional base URL used to build `approveUrl` (`<public-url>/quickconnect?code=...`); falls back to the incoming request host when unset.

## Duplicate Movie Poster Badges

When multiple copies of the same movie exist as separate library items (e.g. a `480p` and a `1080p` release), `KovaForge/jellyfin` automatically draws a small pill badge in the top-right corner of each duplicate's Primary poster showing only what differs (edition, resolution, HDR/DV, video codec, audio codec, channels, container, part number, or file size). To disable this behavior, set `JELLYFIN_DUPLICATE_MOVIE_BADGES=false`.

## Host Blending (Hardware Adaptation)

Under **Dashboard → Server → Host Blending** (and automatically during initial onboarding when `POST /Startup/Complete` finishes), Jellyfin probes the underlying host PC's CPU (physical cores, logical threads, ISA flags), GPU render/device nodes, RAM capacity, SSD vs HDD backing storage, network mounts, and library codec profile:

- **One-click adaptation (`GET /System/HostBlending`, `POST /System/HostBlending/Apply`):** Recommends and applies host-compatible hardware acceleration (`nvenc`, `qsv`, `vaapi`, or safe `none` for legacy GPUs), transcode throttling, segment cleanup, encoding threads, x264 preset, image encoding limit, and library scan concurrency.
- **Built-in runtime & Skia optimisations:** ReadyToRun compilation + Dynamic PGO (`DOTNET_TieredPGO=1`), SIMD-accelerated `SkiaEncoder.SharpenInPlace`, and diff-before-write collection syncing.

## Watchlist

Each profile has its own **Watchlist** view, which appears once a title is saved. Save a movie or series with the bookmark button on its page in the web client.

An external save-for-later app can keep its titles there too. Send the complete list with an administrator API key; entries saved in Jellyfin are not affected:

```bash
curl -fsS -X PUT "<server-url>/Watchlist/Sources/later?userId=<user-id>" \
  -H 'Authorization: MediaBrowser Token="<api-key>"' \
  -H 'Content-Type: application/json' \
  -d '[{"Key":"1","Name":"Margin Call","Type":"Movie","ProductionYear":2011,"ProviderIds":{"Tmdb":"50839"}}]'
```

Lists are stored in `data/watchlists` inside the config volume. See [JFIP012](../../docs/proposals/JFIP012-later-watchlist.md) for how availability is decided.
