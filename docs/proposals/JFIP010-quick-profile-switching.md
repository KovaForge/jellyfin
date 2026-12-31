# JFIP010: Quick profile switching

- **Status:** Implemented
- **Upstream baseline:** Jellyfin `v12.4`, `release-12.z` at `e60484a1ce` (merge base)
- **Commits:** `2ca13557b2`, `d91f085108`, `440d2349cd`, `07eb3b8d21`

## Summary

Switch profiles from the web user menu without signing out.

## Behaviour

Profiles are listed under **Switch User**. A standard profile without a password switches at once. Switching to an administrator shows a Quick Connect code to approve from a device that is already signed in.

## Design

`deploy/profile-switcher.js` is copied into the official web client and added to `index.html` with a content hash. Follow-ups moved it into the user menu, corrected the API path and added the Quick Connect step.

## Evidence

Checked by hand. There is no automated test.

## Upstream compatibility

Depends on the text and roles in the official web client's user menu, so check it after each web update.

## Limits

Web client only, including apps that load the server's web client. The preferred profile order is fixed in the script.
