# JFIP009: Kids mode

- **Status:** Implemented
- **Upstream baseline:** Jellyfin `v12.4`, `release-12.z` at `e60484a1ce` (merge base)
- **Commits:** `551a1ced5b`

## Summary

Limit a child's profile by birth year, and relax the limit as the child grows.

## Behaviour

An administrator sets `KidsBirthYear` in the user policy. The server works out the youngest possible age this year and applies a matching maximum rating. The limit ends at 18.

## Design

`GetEffectiveMaxParentalRating` replaces direct reads of the stored maximum rating in item, collection, playlist and query checks. Australian PG and M scores were separated so that the age steps can tell them apart, and the rating migration was given a new date so that existing libraries are recalculated.

## Evidence

`KidsModeTests`.

## Upstream compatibility

Any new upstream code that reads `MaxParentalRatingScore` directly would bypass Kids mode, so search for it on every upstream merge. The renamed rating migration conflicts if upstream changes it again.

## Limits

The birth year is set through the API. Unrated items follow the profile's separate unrated-items setting.
