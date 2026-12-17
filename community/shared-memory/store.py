# SPDX-License-Identifier: AGPL-3.0-only
"""Storage for shared English-to-Arabic game dialogue.

Callers must authorize uploads independently of storage. Lookups only return
an unambiguous candidate. Reviewed overrides stay in the reviewed pack.
"""

import re
import sqlite3
import unicodedata
from contextlib import closing


def normalize(value):
    return " ".join(unicodedata.normalize("NFC", value).split())


def identity(game, source):
    if not isinstance(game, str) or not re.fullmatch(r"[a-z0-9][a-z0-9_-]{0,63}", game):
        raise ValueError("Invalid game identifier")
    if not isinstance(source, str) or not 1 <= len(source) <= 500:
        raise ValueError("Invalid source length")
    source = normalize(source)
    if not re.search("[A-Za-z]", source):
        raise ValueError("Expected English source text")
    return game, source


class SharedMemory:
    def __init__(self, path):
        self.path = path
        with closing(sqlite3.connect(path)) as db, db:
            db.execute("""
                CREATE TABLE IF NOT EXISTS dialogue (
                    game TEXT NOT NULL,
                    source TEXT NOT NULL,
                    candidate TEXT NOT NULL,
                    disputed INTEGER NOT NULL DEFAULT 0,
                    PRIMARY KEY (game, source)
                ) WITHOUT ROWID
            """)

    def ingest(self, game, pairs):
        """Import one authenticated batch atomically, with idempotent retries."""
        if not isinstance(pairs, list) or not 1 <= len(pairs) <= 64:
            raise ValueError("Invalid batch size")
        valid = []
        for pair in pairs:
            if not isinstance(pair, dict) or pair.keys() != {"source", "arabic"}:
                raise ValueError("Unexpected translation fields")
            game_key, source = identity(game, pair["source"])
            arabic = pair["arabic"]
            if not isinstance(arabic, str) or not 1 <= len(arabic) <= 800:
                raise ValueError("Invalid Arabic length")
            arabic = normalize(arabic)
            if not any(unicodedata.category(char).startswith("L")
                       and unicodedata.name(char, "").startswith("ARABIC") for char in arabic):
                raise ValueError("Expected Arabic translation")
            valid.append((game_key, source, arabic))
        with closing(sqlite3.connect(self.path)) as db, db:
            db.executemany("""
                INSERT INTO dialogue (game, source, candidate) VALUES (?, ?, ?)
                ON CONFLICT (game, source) DO UPDATE SET disputed = 1
                WHERE candidate <> excluded.candidate AND disputed = 0
            """, valid)

    def lookup(self, game, source):
        key = identity(game, source)
        with closing(sqlite3.connect(self.path)) as db:
            result = db.execute("""
                SELECT candidate FROM dialogue WHERE game = ? AND source = ? AND disputed = 0
            """, key).fetchone()
        return None if result is None else result[0]
