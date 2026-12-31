# JFIP004: One-tap Quick Connect approval and webhooks

- **Status:** Implemented
- **Upstream baseline:** Jellyfin `v12.4`, `release-12.z` at `e60484a1ce` (merge base)
- **Commits:** `3c8f49a259`

## Summary

Approve a TV sign-in from a phone without typing a code, with an optional push alert.

## Behaviour

- `/quickconnect` lists pending requests with **Approve** and **Deny**.
- `GET /QuickConnect/Pending` and `DELETE /QuickConnect/Pending/{code}` list and cancel requests.
- An optional webhook, in JSON or ntfy format, fires when a device starts Quick Connect.

## Design

The page is served by the server and reuses the browser's existing Jellyfin sign-in. Pending responses leave out the request secret. The webhook is configured only through environment variables.

## Evidence

`QuickConnectWebhookNotifierTests`, `QuickConnectManagerTests`.

## Upstream compatibility

Extends `IQuickConnect` and `QuickConnectController`; the existing endpoints keep their contracts.

## Limits

Any signed-in profile can list and cancel pending requests. Approving still signs the device in as the approving profile only.
