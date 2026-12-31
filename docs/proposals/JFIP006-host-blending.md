# JFIP006: Host Blending

- **Status:** Implemented
- **Upstream baseline:** Jellyfin `v12.4`, `release-12.z` at `e60484a1ce` (merge base)
- **Commits:** `7fd0967629`

## Summary

Inspect the host computer and recommend settings that suit it.

## Behaviour

- A Dashboard page reports the CPU, GPU, memory, storage and library codecs, and can apply the recommended transcoding, image and scan settings.
- First-time setup applies safe defaults when the settings are still at their upstream values.

## Design

`IHostBlendingService` with `GET /System/HostBlending` and `POST /System/HostBlending/Apply`, both limited to administrators or first-time setup. A failure during setup is logged and does not block the wizard.

## Evidence

`HostBlendingServiceTests`.

## Upstream compatibility

Mostly new files. Small seams in `DashboardController`, `StartupController` and `ApplicationHost`.

## Limits

Recommendations are rules, not benchmarks.
