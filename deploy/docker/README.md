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
