#!/usr/bin/env python3
"""Migrate Plex play history and resume positions into Jellyfin.

Reads one or more Plex SQLite databases (copying each DB plus any -wal and
-shm sibling files into a temporary directory so live Plex databases are never
locked or modified), merges play state per item across sources, matches items
in Jellyfin across four fallback tiers, and updates Jellyfin UserData via HTTP.
"""

from __future__ import annotations

import argparse
import datetime
import json
import os
import re
import shutil
import sqlite3
import sys
import tempfile
import unicodedata
import urllib.error
import urllib.parse
import urllib.request
from dataclasses import dataclass, field
from pathlib import Path
from typing import Any

THETVDB_GUID_RE = re.compile(r"thetvdb://(\d+)/(\d+)/(\d+)")
EXTERNAL_TAG_RE = re.compile(r"^(imdb|tmdb|tvdb)://([^?\s]+)")


@dataclass
class PlayRecord:
    source: str
    kind: str  # "movie", "episode", "unknown"
    title: str
    year: int | None = None
    series_title: str = ""
    season: int | None = None
    episode: int | None = None
    plex_guid: str = ""
    file_path: str | None = None
    norm_path: str | None = None
    provider_ids: dict[str, str] = field(default_factory=dict)
    series_tvdb: str | None = None
    view_count: int = 0
    view_offset_ms: int = 0
    last_viewed_at: int = 0
    orphan: bool = False


@dataclass
class MergedState:
    view_count: int = 0
    view_offset_ms: int = 0
    last_viewed_at: int = 0
    sources: list[str] = field(default_factory=list)
    records: list[PlayRecord] = field(default_factory=list)

    def merge_from(self, rec: PlayRecord) -> None:
        self.records.append(rec)
        if rec.source not in self.sources:
            self.sources.append(rec.source)

        rec_ts = rec.last_viewed_at or 0
        rec_vc = rec.view_count or 0
        rec_off = rec.view_offset_ms or 0

        if len(self.records) == 1:
            self.view_count = rec_vc
            self.view_offset_ms = rec_off
            self.last_viewed_at = rec_ts
            return

        if rec_ts > self.last_viewed_at:
            self.view_offset_ms = rec_off
            self.last_viewed_at = rec_ts
        elif rec_ts == self.last_viewed_at:
            self.view_offset_ms = max(self.view_offset_ms, rec_off)

        self.view_count = max(self.view_count, rec_vc)


def parse_mapping_specs(
    inline_specs: list[str], json_file: str | None = None
) -> list[tuple[str, str]]:
    """Parse FROM=TO mappings and an optional JSON object, sorted longest-prefix first."""
    pairs: list[tuple[str, str]] = []
    if json_file:
        raw = json.loads(Path(json_file).read_text(encoding="utf-8"))
        if not isinstance(raw, dict):
            raise ValueError(f"Path map JSON must be an object: {json_file}")
        for k, v in raw.items():
            pairs.append((str(k), str(v)))
    for spec in inline_specs:
        if "=" not in spec:
            raise ValueError(f"Mapping must use FROM=TO format: {spec!r}")
        src, dst = spec.split("=", 1)
        pairs.append((src, dst))
    return sorted(pairs, key=lambda item: len(item[0]), reverse=True)


def parse_plex_db_specs(specs: list[str]) -> list[tuple[str, str]]:
    """Parse --plex-db values accepting either PATH or LABEL=PATH."""
    result: list[tuple[str, str]] = []
    for idx, spec in enumerate(specs, start=1):
        if "=" in spec and not os.path.exists(spec):
            label, path = spec.split("=", 1)
            result.append((label or f"plex{idx}", path))
        else:
            result.append((f"plex{idx}", spec))
    return result


def apply_prefix_map(
    raw_path: str | None, mappings: list[tuple[str, str]]
) -> str | None:
    if not raw_path:
        return None
    raw_lower = raw_path.lower()
    for src_prefix, dst_prefix in mappings:
        if raw_lower.startswith(src_prefix.lower()):
            return dst_prefix + raw_path[len(src_prefix) :]
    return raw_path


def normalize_title(text: str | None) -> str:
    if not text:
        return ""
    s = unicodedata.normalize("NFKD", text)
    s = "".join(ch for ch in s if not unicodedata.combining(ch))
    s = s.lower().replace("&", " and ")
    return re.sub(r"[^a-z0-9]+", " ", s).strip()


def parse_external_tag(tag: str) -> tuple[str, str] | None:
    m = EXTERNAL_TAG_RE.match(tag.strip())
    if not m:
        return None
    scheme, val = m.group(1).lower(), m.group(2).strip("/")
    key_map = {"imdb": "Imdb", "tmdb": "Tmdb", "tvdb": "Tvdb"}
    return key_map[scheme], val


def open_plex_snapshot(db_path: str, tmp_dir: Path, label: str) -> sqlite3.Connection:
    src = Path(db_path)
    if not src.exists():
        raise FileNotFoundError(f"Plex DB not found: {src}")
    dst = tmp_dir / f"{label}.db"
    shutil.copy2(src, dst)
    for ext in ("-wal", "-shm"):
        sib = Path(str(src) + ext)
        if sib.exists():
            shutil.copy2(sib, Path(str(dst) + ext))
    return sqlite3.connect(str(dst))


def load_plex_records(
    db_path: str,
    source_name: str,
    plex_username: str,
    path_mappings: list[tuple[str, str]],
) -> list[PlayRecord]:
    records: list[PlayRecord] = []
    with tempfile.TemporaryDirectory(prefix=f"plex-{source_name}-") as td:
        con = open_plex_snapshot(db_path, Path(td), source_name)
        try:
            cur = con.cursor()
            acct_row = cur.execute(
                "SELECT id FROM accounts WHERE lower(name) = lower(?) LIMIT 1",
                (plex_username,),
            ).fetchone()
            if not acct_row:
                available = [
                    r[0]
                    for r in cur.execute(
                        "SELECT name FROM accounts WHERE name IS NOT NULL AND name != '' ORDER BY id"
                    )
                ]
                raise RuntimeError(
                    f"Plex account '{plex_username}' not found in {db_path}. Available: {available}"
                )
            account_id = acct_row[0]

            provider_map: dict[int, dict[str, str]] = {}
            for item_id, tag in cur.execute(
                """
                SELECT tg.metadata_item_id, t.tag
                FROM taggings tg
                JOIN tags t ON t.id = tg.tag_id
                WHERE t.tag_type = 314
                """
            ):
                parsed = parse_external_tag(tag)
                if parsed:
                    provider_map.setdefault(item_id, {})[parsed[0]] = parsed[1]

            file_rows = cur.execute(
                """
                SELECT
                    mi.id,
                    mi.metadata_type,
                    mi.title,
                    mi.year,
                    mi."index" AS ep_index,
                    season."index" AS season_index,
                    show.id AS show_id,
                    show.title AS show_title,
                    mis.guid,
                    mis.view_count,
                    mis.view_offset,
                    mis.last_viewed_at,
                    mp.file
                FROM metadata_item_settings mis
                JOIN metadata_items mi ON mi.guid = mis.guid
                LEFT JOIN metadata_items season ON season.id = mi.parent_id
                LEFT JOIN metadata_items show ON show.id = season.parent_id
                JOIN media_items md ON md.metadata_item_id = mi.id
                JOIN media_parts mp ON mp.media_item_id = md.id
                WHERE mis.account_id = ?
                  AND mi.metadata_type IN (1, 4)
                  AND (COALESCE(mis.view_count, 0) > 0 OR COALESCE(mis.view_offset, 0) > 0)
                """,
                (account_id,),
            ).fetchall()

            seen_file_guids: set[str] = set()
            for row in file_rows:
                (
                    item_id,
                    mtype,
                    title,
                    year,
                    ep_idx,
                    season_idx,
                    show_id,
                    show_title,
                    guid,
                    vc,
                    voff,
                    last_ts,
                    raw_file,
                ) = row
                seen_file_guids.add(guid)
                norm_path = apply_prefix_map(raw_file, path_mappings)
                pids = dict(provider_map.get(item_id, {}))
                series_tvdb = (
                    provider_map.get(show_id, {}).get("Tvdb") if show_id else None
                )
                records.append(
                    PlayRecord(
                        source=source_name,
                        kind="movie" if mtype == 1 else "episode",
                        title=title or "",
                        year=year,
                        series_title=show_title or "",
                        season=season_idx,
                        episode=ep_idx,
                        plex_guid=guid,
                        file_path=raw_file,
                        norm_path=norm_path,
                        provider_ids=pids,
                        series_tvdb=series_tvdb,
                        view_count=int(vc or 0),
                        view_offset_ms=int(voff or 0),
                        last_viewed_at=int(last_ts or 0),
                        orphan=False,
                    )
                )

            orphan_rows = cur.execute(
                """
                SELECT
                    mis.guid,
                    mis.view_count,
                    mis.view_offset,
                    mis.last_viewed_at,
                    miv.metadata_type,
                    miv.grandparent_title,
                    miv.parent_index,
                    miv."index",
                    miv.title
                FROM metadata_item_settings mis
                LEFT JOIN metadata_items mi ON mi.guid = mis.guid
                LEFT JOIN metadata_item_views miv
                  ON miv.guid = mis.guid AND miv.account_id = mis.account_id
                WHERE mis.account_id = ?
                  AND mi.id IS NULL
                  AND (COALESCE(mis.view_count, 0) > 0 OR COALESCE(mis.view_offset, 0) > 0)
                GROUP BY mis.guid
                """,
                (account_id,),
            ).fetchall()

            for (
                guid,
                vc,
                voff,
                last_ts,
                mtype,
                gp_title,
                p_idx,
                idx,
                title,
            ) in orphan_rows:
                if guid in seen_file_guids:
                    continue
                series_tvdb = None
                season = p_idx
                episode = idx
                kind = (
                    "movie"
                    if mtype == 1
                    else ("episode" if mtype == 4 else "unknown")
                )

                m = THETVDB_GUID_RE.search(guid or "")
                if m:
                    series_tvdb = m.group(1)
                    if season is None:
                        season = int(m.group(2))
                    if episode is None:
                        episode = int(m.group(3))
                    kind = "episode"

                if kind == "unknown" and not (gp_title or title):
                    continue

                records.append(
                    PlayRecord(
                        source=source_name,
                        kind=kind,
                        title=title or "",
                        series_title=gp_title or "",
                        season=season,
                        episode=episode,
                        plex_guid=guid or "",
                        series_tvdb=series_tvdb,
                        view_count=int(vc or 0),
                        view_offset_ms=int(voff or 0),
                        last_viewed_at=int(last_ts or 0),
                        orphan=True,
                    )
                )
        finally:
            con.close()
    return records


class JellyfinClient:
    def __init__(self, base_url: str) -> None:
        self.base_url = base_url.rstrip("/")
        self.token: str | None = None
        self.user_id: str | None = None
        self.auth_header_prefix = (
            'MediaBrowser Client="PlexMigration", Device="CLI", '
            'DeviceId="plex-migration-cli", Version="1.0.0"'
        )

    def _request(self, method: str, path: str, body: Any = None) -> Any:
        url = f"{self.base_url}{path}"
        headers = {
            "Accept": "application/json",
            "Authorization": (
                f'{self.auth_header_prefix}, Token="{self.token}"'
                if self.token
                else self.auth_header_prefix
            ),
        }
        data = None
        if body is not None:
            data = json.dumps(body).encode("utf-8")
            headers["Content-Type"] = "application/json"

        req = urllib.request.Request(url, data=data, headers=headers, method=method)
        try:
            with urllib.request.urlopen(req, timeout=30) as resp:
                raw = resp.read()
                return json.loads(raw.decode("utf-8")) if raw else None
        except urllib.error.HTTPError as exc:
            err_body = exc.read().decode("utf-8", errors="replace")
            raise RuntimeError(f"HTTP {exc.code} on {method} {path}: {err_body}") from exc

    def authenticate_password(self, username: str, password: str) -> None:
        resp = self._request(
            "POST",
            "/Users/AuthenticateByName",
            {"Username": username, "Pw": password},
        )
        self.token = resp["AccessToken"]
        self.user_id = resp["User"]["Id"]

    def authenticate_api_key(self, username: str, api_key: str) -> None:
        self.token = api_key
        users = self._request("GET", "/Users")
        for user in users:
            if (user.get("Name") or "").lower() == username.lower():
                self.user_id = user["Id"]
                return
        raise RuntimeError(f"Jellyfin user '{username}' not found")

    def get_all_items(self, item_types: str, fields: str) -> list[dict[str, Any]]:
        assert self.user_id
        items: list[dict[str, Any]] = []
        start = 0
        limit = 1000
        while True:
            qs = urllib.parse.urlencode(
                {
                    "Recursive": "true",
                    "IncludeItemTypes": item_types,
                    "Fields": fields,
                    "StartIndex": start,
                    "Limit": limit,
                }
            )
            page = self._request("GET", f"/Users/{self.user_id}/Items?{qs}")
            batch = page.get("Items", [])
            items.extend(batch)
            total = page.get("TotalRecordCount", len(items))
            start += len(batch)
            if not batch or start >= total:
                break
        return items

    def update_user_data(self, item_id: str, payload: dict[str, Any]) -> dict[str, Any]:
        assert self.user_id
        return self._request(
            "POST",
            f"/UserItems/{item_id}/UserData?userId={self.user_id}",
            payload,
        )

    def get_played_count(self) -> int:
        assert self.user_id
        qs = urllib.parse.urlencode(
            {
                "Recursive": "true",
                "Filters": "IsPlayed",
                "IncludeItemTypes": "Movie,Episode,Video",
                "Limit": 1,
            }
        )
        return self._request("GET", f"/Users/{self.user_id}/Items?{qs}").get(
            "TotalRecordCount", 0
        )

    def get_resume_items(self, limit: int = 50) -> dict[str, Any]:
        assert self.user_id
        qs = urllib.parse.urlencode({"Limit": limit, "MediaTypes": "Video"})
        return self._request("GET", f"/Users/{self.user_id}/Items/Resume?{qs}")


def build_jellyfin_indexes(
    playable_items: list[dict[str, Any]], series_items: list[dict[str, Any]]
) -> dict[str, Any]:
    by_id: dict[str, dict[str, Any]] = {}
    by_path_exact: dict[str, dict[str, Any]] = {}
    by_path_lower: dict[str, dict[str, Any]] = {}
    by_basename_all: dict[str, list[dict[str, Any]]] = {}
    by_movie_provider: dict[tuple[str, str], dict[str, Any]] = {}
    by_movie_title_year: dict[tuple[str, int | None], list[dict[str, Any]]] = {}
    by_series_tvdb_ep: dict[tuple[str, int, int], dict[str, Any]] = {}
    by_series_name_ep: dict[tuple[str, int, int], dict[str, Any]] = {}

    series_by_id: dict[str, dict[str, Any]] = {s["Id"]: s for s in series_items}

    for item in playable_items:
        by_id[item["Id"]] = item
        path = item.get("Path") or ""
        if path:
            by_path_exact[path] = item
            by_path_lower[path.lower()] = item
            base = os.path.basename(path).lower()
            by_basename_all.setdefault(base, []).append(item)

        pids = item.get("ProviderIds") or {}
        itype = item.get("Type")
        if itype in ("Movie", "Video"):
            for k in ("Imdb", "Tmdb", "Tvdb"):
                v = pids.get(k)
                if v:
                    by_movie_provider[(k, str(v))] = item
            nt = normalize_title(item.get("Name"))
            if nt:
                by_movie_title_year.setdefault((nt, item.get("ProductionYear")), []).append(
                    item
                )
                by_movie_title_year.setdefault((nt, None), []).append(item)
        elif itype == "Episode":
            season = item.get("ParentIndexNumber")
            ep = item.get("IndexNumber")
            if season is not None and ep is not None:
                sid = item.get("SeriesId")
                series = series_by_id.get(sid) if sid else None
                if series:
                    spids = series.get("ProviderIds") or {}
                    if spids.get("Tvdb"):
                        by_series_tvdb_ep[(str(spids["Tvdb"]), int(season), int(ep))] = item
                    snorm = normalize_title(series.get("Name"))
                    if snorm:
                        by_series_name_ep[(snorm, int(season), int(ep))] = item
                elif item.get("SeriesName"):
                    snorm = normalize_title(item.get("SeriesName"))
                    if snorm:
                        by_series_name_ep[(snorm, int(season), int(ep))] = item

    by_unique_basename = {
        b: lst[0] for b, lst in by_basename_all.items() if len(lst) == 1
    }
    return {
        "by_id": by_id,
        "by_path_exact": by_path_exact,
        "by_path_lower": by_path_lower,
        "by_unique_basename": by_unique_basename,
        "by_movie_provider": by_movie_provider,
        "by_movie_title_year": by_movie_title_year,
        "by_series_tvdb_ep": by_series_tvdb_ep,
        "by_series_name_ep": by_series_name_ep,
    }


def match_record(
    rec: PlayRecord, idx: dict[str, Any]
) -> tuple[dict[str, Any] | None, str]:
    # Tier 1: Exact normalized path (then case-insensitive path)
    if rec.norm_path:
        hit = idx["by_path_exact"].get(rec.norm_path)
        if hit:
            return hit, "path_exact"
        hit = idx["by_path_lower"].get(rec.norm_path.lower())
        if hit:
            return hit, "path_ci"

        # Tier 2: Unique filename basename
        base = os.path.basename(rec.norm_path).lower()
        hit = idx["by_unique_basename"].get(base)
        if hit:
            return hit, "unique_basename"

    # Tier 3: External Provider ID
    if rec.kind == "movie":
        for k in ("Imdb", "Tmdb", "Tvdb"):
            v = rec.provider_ids.get(k)
            if v:
                hit = idx["by_movie_provider"].get((k, str(v)))
                if hit:
                    return hit, f"provider_{k.lower()}"
    elif (
        rec.kind == "episode"
        and rec.series_tvdb
        and rec.season is not None
        and rec.episode is not None
    ):
        hit = idx["by_series_tvdb_ep"].get(
            (str(rec.series_tvdb), int(rec.season), int(rec.episode))
        )
        if hit:
            return hit, "series_tvdb_sxe"

    # Tier 4: Normalized title / series+SxxExx
    if (
        rec.kind == "episode"
        and rec.series_title
        and rec.season is not None
        and rec.episode is not None
    ):
        hit = idx["by_series_name_ep"].get(
            (normalize_title(rec.series_title), int(rec.season), int(rec.episode))
        )
        if hit:
            return hit, "series_name_sxe"
    elif rec.kind == "movie" and rec.title:
        nt = normalize_title(rec.title)
        if rec.year is not None:
            candidates = idx["by_movie_title_year"].get((nt, rec.year), [])
            if len(candidates) == 1:
                return candidates[0], "movie_title_year"
        candidates = idx["by_movie_title_year"].get((nt, None), [])
        if len(candidates) == 1:
            return candidates[0], "movie_title"

    return None, "unmatched"


def compute_user_data_payload(
    state: MergedState, runtime_ticks: int | None
) -> tuple[dict[str, Any], bool, int, int]:
    played = state.view_count > 0
    play_count = state.view_count if played else 0

    ticks = int(state.view_offset_ms) * 10_000 if state.view_offset_ms > 0 else 0
    if ticks > 0 and runtime_ticks and ticks >= runtime_ticks:
        ticks = max(0, int(runtime_ticks) - 10_000_000)

    payload: dict[str, Any] = {
        "Played": played,
        "PlayCount": play_count,
        "PlaybackPositionTicks": ticks,
    }
    if state.last_viewed_at > 0:
        payload["LastPlayedDate"] = datetime.datetime.fromtimestamp(
            state.last_viewed_at, tz=datetime.timezone.utc
        ).strftime("%Y-%m-%dT%H:%M:%SZ")
    return payload, played, play_count, ticks


def main() -> int:
    parser = argparse.ArgumentParser(
        description="Migrate Plex watch history and resume positions into Jellyfin."
    )
    parser.add_argument("--jellyfin-url", default="http://127.0.0.1:8096")
    parser.add_argument(
        "--jellyfin-user", required=True, help="Target Jellyfin username"
    )
    parser.add_argument(
        "--plex-user",
        default="",
        help="Source Plex account name (defaults to --jellyfin-user)",
    )
    parser.add_argument("--password", default="", help="Jellyfin user password")
    parser.add_argument(
        "--password-file", default="", help="File containing Jellyfin user password"
    )
    parser.add_argument(
        "--api-key",
        default="",
        help="Jellyfin admin API key (alternative to --password)",
    )
    parser.add_argument(
        "--plex-db",
        action="append",
        required=True,
        help="Path or LABEL=PATH to com.plexapp.plugins.library.db (repeatable to merge)",
    )
    parser.add_argument(
        "--path-map",
        action="append",
        default=[],
        help="Prefix rewrite FROM=TO from Plex path to Jellyfin container path (repeatable)",
    )
    parser.add_argument(
        "--path-map-file",
        default="",
        help="Optional JSON file mapping Plex path prefixes to Jellyfin path prefixes",
    )
    parser.add_argument(
        "--host-path-map",
        action="append",
        default=[],
        help="Optional FROM=TO mapping from Jellyfin path to local filesystem path for exists_on_disk checks",
    )
    parser.add_argument(
        "--dry-run",
        action="store_true",
        help="Compute matches and write report without updating Jellyfin",
    )
    parser.add_argument("--report-path", default="migration-report.json")
    args = parser.parse_args()

    plex_username = args.plex_user or args.jellyfin_user
    password = args.password
    if not password and args.password_file:
        password = Path(args.password_file).read_text(encoding="utf-8").strip()

    if not args.api_key and not password:
        print(
            "Error: provide --api-key, --password, or --password-file",
            file=sys.stderr,
        )
        return 2

    path_mappings = parse_mapping_specs(
        args.path_map, args.path_map_file or None
    )
    host_mappings = parse_mapping_specs(args.host_path_map)
    plex_dbs = parse_plex_db_specs(args.plex_db)

    all_records: list[PlayRecord] = []
    per_source_counts: dict[str, int] = {}
    for label, db_path in plex_dbs:
        recs = load_plex_records(db_path, label, plex_username, path_mappings)
        per_source_counts[label] = len(recs)
        all_records.extend(recs)

    client = JellyfinClient(args.jellyfin_url)
    if args.api_key:
        client.authenticate_api_key(args.jellyfin_user, args.api_key)
    else:
        client.authenticate_password(args.jellyfin_user, password)

    playable = client.get_all_items(
        "Movie,Episode,Video", "Path,ProviderIds,RunTimeTicks"
    )
    series = client.get_all_items("Series", "ProviderIds")
    idx = build_jellyfin_indexes(playable, series)

    tier_counts: dict[str, int] = {}
    matched_states: dict[str, MergedState] = {}
    unmatched_records: list[dict[str, Any]] = []

    ordered = sorted(all_records, key=lambda r: (r.orphan, -(r.last_viewed_at or 0)))
    for rec in ordered:
        jf_item, tier = match_record(rec, idx)
        if jf_item is None:
            host_path = (
                apply_prefix_map(rec.norm_path, host_mappings)
                if host_mappings
                else rec.norm_path
            )
            exists_on_disk = bool(host_path and os.path.exists(host_path))
            unmatched_records.append(
                {
                    "source": rec.source,
                    "kind": rec.kind,
                    "title": rec.title,
                    "series_title": rec.series_title,
                    "season": rec.season,
                    "episode": rec.episode,
                    "plex_guid": rec.plex_guid,
                    "file_path": rec.file_path,
                    "norm_path": rec.norm_path,
                    "exists_on_disk": exists_on_disk,
                    "orphan": rec.orphan,
                    "view_count": rec.view_count,
                    "view_offset_ms": rec.view_offset_ms,
                    "last_viewed_at": rec.last_viewed_at,
                }
            )
            continue

        tier_counts[tier] = tier_counts.get(tier, 0) + 1
        state = matched_states.setdefault(jf_item["Id"], MergedState())
        state.merge_from(rec)

    applied_count = 0
    watched_count = 0
    resumable_count = 0
    sample_resumes: list[dict[str, Any]] = []

    for item_id, state in matched_states.items():
        jf_item = idx["by_id"][item_id]
        payload, played, play_count, ticks = compute_user_data_payload(
            state, jf_item.get("RunTimeTicks")
        )

        if played:
            watched_count += 1
        if ticks > 0:
            resumable_count += 1
            if len(sample_resumes) < 20:
                sample_resumes.append(
                    {
                        "id": item_id,
                        "name": jf_item.get("Name"),
                        "series": jf_item.get("SeriesName"),
                        "season": jf_item.get("ParentIndexNumber"),
                        "episode": jf_item.get("IndexNumber"),
                        "played": played,
                        "play_count": play_count,
                        "position_ticks": ticks,
                        "position_seconds": round(ticks / 10_000_000, 1),
                        "sources": state.sources,
                    }
                )

        if not args.dry_run:
            client.update_user_data(item_id, payload)
        applied_count += 1

    unmatched_on_disk = [u for u in unmatched_records if u["exists_on_disk"]]
    unmatched_orphans = [u for u in unmatched_records if u["orphan"]]
    unmatched_missing_files = [
        u for u in unmatched_records if not u["orphan"] and not u["exists_on_disk"]
    ]

    report: dict[str, Any] = {
        "dry_run": args.dry_run,
        "jellyfin_user": args.jellyfin_user,
        "plex_user": plex_username,
        "jellyfin_url": args.jellyfin_url,
        "jellyfin_library_items": len(playable),
        "jellyfin_series": len(series),
        "plex_records_extracted": per_source_counts,
        "unique_jellyfin_items_matched": len(matched_states),
        "match_tiers_record_hits": tier_counts,
        "applied_updates": applied_count,
        "watched_items_migrated": watched_count,
        "resumable_items_migrated": resumable_count,
        "sample_resumes": sample_resumes,
        "unmatched_summary": {
            "total_records": len(unmatched_records),
            "existing_on_disk": len(unmatched_on_disk),
            "deleted_or_missing_files": len(unmatched_missing_files),
            "orphan_history_without_match": len(unmatched_orphans),
        },
        "unmatched_existing_on_disk": unmatched_on_disk[:50],
        "unmatched_orphans_sample": unmatched_orphans[:30],
    }

    if not args.dry_run:
        resume_resp = client.get_resume_items(limit=50)
        report["jellyfin_post_verify"] = {
            "total_played_in_jellyfin": client.get_played_count(),
            "total_resumable_in_jellyfin": resume_resp.get("TotalRecordCount", 0),
            "top_resume_items": [
                {
                    "Name": it.get("Name"),
                    "SeriesName": it.get("SeriesName"),
                    "Type": it.get("Type"),
                    "PlaybackPositionTicks": (it.get("UserData") or {}).get(
                        "PlaybackPositionTicks"
                    ),
                    "Played": (it.get("UserData") or {}).get("Played"),
                    "PlayCount": (it.get("UserData") or {}).get("PlayCount"),
                }
                for it in resume_resp.get("Items", [])[:15]
            ],
        }

    Path(args.report_path).write_text(
        json.dumps(report, indent=2), encoding="utf-8"
    )
    print(
        json.dumps(
            {
                k: v
                for k, v in report.items()
                if k not in ("unmatched_existing_on_disk", "unmatched_orphans_sample")
            },
            indent=2,
        )
    )
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
