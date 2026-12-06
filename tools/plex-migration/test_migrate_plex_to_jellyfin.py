#!/usr/bin/env python3
"""Unit tests for migrate_plex_to_jellyfin.py."""

from __future__ import annotations

import json
import sqlite3
import tempfile
import unittest
from pathlib import Path

from migrate_plex_to_jellyfin import (
    MergedState,
    PlayRecord,
    apply_prefix_map,
    build_jellyfin_indexes,
    compute_user_data_payload,
    load_plex_records,
    match_record,
    parse_mapping_specs,
)


def create_synthetic_plex_db(db_path: Path, wal_mode: bool = False) -> None:
    con = sqlite3.connect(str(db_path))
    if wal_mode:
        con.execute("PRAGMA journal_mode=WAL")
    cur = con.cursor()
    cur.executescript(
        """
        CREATE TABLE accounts (id INTEGER PRIMARY KEY, name TEXT);
        CREATE TABLE metadata_items (
            id INTEGER PRIMARY KEY,
            metadata_type INTEGER,
            parent_id INTEGER,
            title TEXT,
            year INTEGER,
            "index" INTEGER,
            guid TEXT
        );
        CREATE TABLE media_items (id INTEGER PRIMARY KEY, metadata_item_id INTEGER);
        CREATE TABLE media_parts (id INTEGER PRIMARY KEY, media_item_id INTEGER, file TEXT);
        CREATE TABLE tags (id INTEGER PRIMARY KEY, tag TEXT, tag_type INTEGER);
        CREATE TABLE taggings (id INTEGER PRIMARY KEY, metadata_item_id INTEGER, tag_id INTEGER);
        CREATE TABLE metadata_item_settings (
            id INTEGER PRIMARY KEY,
            account_id INTEGER,
            guid TEXT,
            view_count INTEGER,
            view_offset INTEGER,
            last_viewed_at INTEGER
        );
        CREATE TABLE metadata_item_views (
            id INTEGER PRIMARY KEY,
            account_id INTEGER,
            guid TEXT,
            metadata_type INTEGER,
            grandparent_title TEXT,
            parent_index INTEGER,
            "index" INTEGER,
            title TEXT
        );
        """
    )

    cur.execute("INSERT INTO accounts (id, name) VALUES (1, 'alice')")

    # Movie with external provider IDs
    cur.execute(
        "INSERT INTO metadata_items VALUES (10, 1, NULL, 'Sample Film', 2022, NULL, 'plex://movie/m1')"
    )
    cur.execute("INSERT INTO media_items VALUES (100, 10)")
    cur.execute(
        "INSERT INTO media_parts VALUES (1000, 100, '/volume1/Movies/Sample Film (2022)/Sample.Film.mkv')"
    )
    cur.execute("INSERT INTO tags VALUES (1, 'imdb://tt1234567', 314)")
    cur.execute("INSERT INTO tags VALUES (2, 'tmdb://998877', 314)")
    cur.execute("INSERT INTO taggings VALUES (1, 10, 1)")
    cur.execute("INSERT INTO taggings VALUES (2, 10, 2)")
    cur.execute(
        "INSERT INTO metadata_item_settings VALUES (1, 1, 'plex://movie/m1', 1, 120000, 1700000000)"
    )

    # Show -> Season -> Episode
    cur.execute(
        "INSERT INTO metadata_items VALUES (20, 2, NULL, 'Example Show', 2020, NULL, 'plex://show/s1')"
    )
    cur.execute(
        "INSERT INTO metadata_items VALUES (21, 3, 20, 'Season 1', NULL, 1, 'plex://season/se1')"
    )
    cur.execute(
        "INSERT INTO metadata_items VALUES (22, 4, 21, 'Pilot', 2020, 1, 'plex://episode/ep1')"
    )
    cur.execute("INSERT INTO media_items VALUES (200, 22)")
    cur.execute(
        "INSERT INTO media_parts VALUES (2000, 200, '/volume1/TV/Example Show/Season 01/S01E01.mkv')"
    )
    cur.execute("INSERT INTO tags VALUES (3, 'tvdb://555111', 314)")
    cur.execute("INSERT INTO taggings VALUES (3, 20, 3)")
    cur.execute(
        "INSERT INTO metadata_item_settings VALUES (2, 1, 'plex://episode/ep1', 2, 0, 1700000500)"
    )

    # Legacy orphan episode using com.plexapp.agents.thetvdb://
    cur.execute(
        "INSERT INTO metadata_item_settings VALUES (3, 1, 'com.plexapp.agents.thetvdb://555111/1/2?lang=en', 1, 45000, 1690000000)"
    )
    cur.execute(
        "INSERT INTO metadata_item_views VALUES (1, 1, 'com.plexapp.agents.thetvdb://555111/1/2?lang=en', 4, 'Example Show', 1, 2, 'Episode Two')"
    )

    con.commit()
    con.close()


class TestMigratePlexToJellyfin(unittest.TestCase):
    def test_path_mapping_longest_and_case_insensitive(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            map_file = Path(td) / "map.json"
            map_file.write_text(
                json.dumps({"/volume1/": "/media/root/", "/volume1/TV/": "/media/tv/"}),
                encoding="utf-8",
            )
            mappings = parse_mapping_specs(["/mnt/nas/=/media/"], str(map_file))
            self.assertEqual(
                apply_prefix_map("/volume1/tv/Show/ep1.mkv", mappings),
                "/media/tv/Show/ep1.mkv",
            )
            self.assertEqual(
                apply_prefix_map("/mnt/nas/Movies/a.mkv", mappings),
                "/media/Movies/a.mkv",
            )

    def test_merge_newer_timestamp_wins_offset_and_clears_finished(self) -> None:
        older = PlayRecord(
            source="nas",
            kind="movie",
            title="Movie",
            view_count=0,
            view_offset_ms=500_000,
            last_viewed_at=1000,
        )
        newer_finished = PlayRecord(
            source="pc",
            kind="movie",
            title="Movie",
            view_count=1,
            view_offset_ms=0,
            last_viewed_at=2000,
        )
        state = MergedState()
        state.merge_from(older)
        state.merge_from(newer_finished)
        self.assertEqual(state.view_count, 1)
        self.assertEqual(state.view_offset_ms, 0)
        self.assertEqual(state.last_viewed_at, 2000)

        # Equal timestamp keeps largest view_offset and max view_count
        tie = PlayRecord(
            source="other",
            kind="movie",
            title="Movie",
            view_count=3,
            view_offset_ms=250_000,
            last_viewed_at=2000,
        )
        state.merge_from(tie)
        self.assertEqual(state.view_count, 3)
        self.assertEqual(state.view_offset_ms, 250_000)

    def test_load_synthetic_plex_db_with_wal_and_orphans(self) -> None:
        with tempfile.TemporaryDirectory() as td:
            db_path = Path(td) / "com.plexapp.plugins.library.db"
            create_synthetic_plex_db(db_path, wal_mode=True)
            mappings = parse_mapping_specs(
                [
                    "/volume1/Movies/=/media/movies/",
                    "/volume1/TV/=/media/tv/",
                ]
            )
            recs = load_plex_records(str(db_path), "nas", "alice", mappings)
            self.assertEqual(len(recs), 3)

            by_guid = {r.plex_guid: r for r in recs}
            movie = by_guid["plex://movie/m1"]
            self.assertEqual(movie.norm_path, "/media/movies/Sample Film (2022)/Sample.Film.mkv")
            self.assertEqual(movie.provider_ids, {"Imdb": "tt1234567", "Tmdb": "998877"})

            ep = by_guid["plex://episode/ep1"]
            self.assertEqual(ep.series_tvdb, "555111")
            self.assertEqual((ep.season, ep.episode), (1, 1))

            orphan = by_guid["com.plexapp.agents.thetvdb://555111/1/2?lang=en"]
            self.assertTrue(orphan.orphan)
            self.assertEqual(orphan.kind, "episode")
            self.assertEqual(orphan.series_tvdb, "555111")
            self.assertEqual((orphan.season, orphan.episode), (1, 2))
            self.assertEqual(orphan.view_offset_ms, 45000)

    def test_four_tier_matching_and_payload_clamping(self) -> None:
        series_items = [
            {"Id": "ser1", "Name": "Example Show", "ProviderIds": {"Tvdb": "555111"}},
            {"Id": "ser2", "Name": "Name and Only Show", "ProviderIds": {}},
        ]
        playable_items = [
            {
                "Id": "jf-m1",
                "Type": "Movie",
                "Name": "Sample Film",
                "ProductionYear": 2022,
                "Path": "/media/movies/Sample Film (2022)/Sample.Film.mkv",
                "ProviderIds": {"Imdb": "tt1234567"},
                "RunTimeTicks": 1_000_000_000,
            },
            {
                "Id": "jf-m2",
                "Type": "Movie",
                "Name": "Moved Film",
                "ProductionYear": 2021,
                "Path": "/media/movies/NewFolder/Unique.Moved.Film.2021.mkv",
                "ProviderIds": {"Tmdb": "444333"},
            },
            {
                "Id": "jf-ep2",
                "Type": "Episode",
                "Name": "Episode Two",
                "SeriesId": "ser1",
                "SeriesName": "Example Show",
                "ParentIndexNumber": 1,
                "IndexNumber": 2,
                "Path": "/media/tv/Example Show/S01E02.mkv",
                "ProviderIds": {},
            },
            {
                "Id": "jf-ep3",
                "Type": "Episode",
                "Name": "Third",
                "SeriesId": "ser2",
                "SeriesName": "Name Only Show",
                "ParentIndexNumber": 2,
                "IndexNumber": 5,
                "Path": "/media/tv/Name Only Show/S02E05.mkv",
                "ProviderIds": {},
            },
        ]
        idx = build_jellyfin_indexes(playable_items, series_items)

        # Tier 1: exact path
        hit, tier = match_record(
            PlayRecord(
                source="s",
                kind="movie",
                title="Sample Film",
                norm_path="/media/movies/Sample Film (2022)/Sample.Film.mkv",
            ),
            idx,
        )
        self.assertEqual((hit["Id"], tier), ("jf-m1", "path_exact"))

        # Tier 2: unique basename
        hit, tier = match_record(
            PlayRecord(
                source="s",
                kind="movie",
                title="Moved Film",
                norm_path="/old/path/Unique.Moved.Film.2021.mkv",
            ),
            idx,
        )
        self.assertEqual((hit["Id"], tier), ("jf-m2", "unique_basename"))

        # Tier 3: provider ID (movie tmdb and episode series_tvdb)
        hit, tier = match_record(
            PlayRecord(
                source="s",
                kind="movie",
                title="Other",
                provider_ids={"Tmdb": "444333"},
            ),
            idx,
        )
        self.assertEqual((hit["Id"], tier), ("jf-m2", "provider_tmdb"))

        hit, tier = match_record(
            PlayRecord(
                source="s",
                kind="episode",
                title="Episode Two",
                series_tvdb="555111",
                season=1,
                episode=2,
                orphan=True,
            ),
            idx,
        )
        self.assertEqual((hit["Id"], tier), ("jf-ep2", "series_tvdb_sxe"))

        # Tier 4: normalized series name + SxxExx
        hit, tier = match_record(
            PlayRecord(
                source="s",
                kind="episode",
                title="Third",
                series_title="Name & Only Show!",
                season=2,
                episode=5,
                orphan=True,
            ),
            idx,
        )
        self.assertEqual((hit["Id"], tier), ("jf-ep3", "series_name_sxe"))

        # Clamping PlaybackPositionTicks below RunTimeTicks
        state = MergedState(view_count=1, view_offset_ms=200_000, last_viewed_at=1700000000)
        payload, played, play_count, ticks = compute_user_data_payload(state, 1_000_000_000)
        self.assertTrue(played)
        self.assertEqual(play_count, 1)
        self.assertEqual(ticks, 990_000_000)
        self.assertEqual(payload["LastPlayedDate"], "2023-11-14T22:13:20Z")


if __name__ == "__main__":
    unittest.main()
