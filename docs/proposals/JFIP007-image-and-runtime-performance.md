# JFIP007: Image and runtime performance

- **Status:** Implemented
- **Upstream baseline:** Jellyfin `v12.4`, `release-12.z` at `e60484a1ce` (merge base)
- **Commits:** The image and Docker parts of `7fd0967629`

## Summary

Reduce the CPU cost of poster resizing and server start-up.

## Behaviour

No visible change. Resized images use a vectorised sharpening pass, and the container uses ReadyToRun code with Dynamic PGO.

## Design

`SkiaEncoder` processes sixteen bytes at a time where the hardware allows it, and uses the same integer kernel for edges and unsupported hardware.

## Evidence

`SkiaEncoderSharpenTests`. No before and after timings were recorded with the change, so no speed-up is claimed here.

## Upstream compatibility

Replaces the body of one upstream method in `SkiaEncoder`, which is a conflict point if upstream tunes the kernel.

## Limits

ReadyToRun and Dynamic PGO apply to the container build only.
