# JFIP001: Docker packaging and build identification

- **Status:** Implemented
- **Upstream baseline:** Jellyfin `v12.4`, `release-12.z` at `e60484a1ce` (merge base)
- **Commits:** `2cf9c3c8bc`, `95f5ef6888`, `66cd3d57e0`, `2c1a53944c`

## Summary

Build the fork as a container on top of the official runtime image, and make it obvious which build is running without breaking clients that parse the version.

## Behaviour

- `deploy/docker/Dockerfile` publishes the server and replaces the server binaries in `jellyfin/jellyfin:12.4`, keeping the official web client and ffmpeg.
- `/System/Info/Public` keeps the numeric version `12.4.0`.
- The fork identifies itself through the `X-Jellyfin-Fork` header, the `kovaforge` package name, the assembly informational version and the Dashboard build version.

## Design

The first version put the suffix in the public version string. The follow-up restored the numeric value because the Jellyfin SDK rejects a suffixed version. The Dashboard chunk is patched at image build time, renamed to its new hash, and re-referenced from the runtime bundle and `index.html` so browsers do not serve the old chunk. Every patch step is checked with `grep`, so an upstream web change fails the build instead of shipping unpatched.

## Evidence

`SharedVersion.cs`, `Jellyfin.Server/Startup.cs`, `deploy/docker/`. No automated test; the image build checks its own patches.

## Upstream compatibility

The base image tag, the Dashboard text match and the version strings must be updated together when moving to a new upstream release.

## Limits

The image targets `linux-x64` only.
