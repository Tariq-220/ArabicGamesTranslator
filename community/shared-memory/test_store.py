# SPDX-License-Identifier: AGPL-3.0-only
import tempfile
import unittest
from pathlib import Path

from store import SharedMemory


class SharedMemoryTest(unittest.TestCase):
    def setUp(self):
        folder = tempfile.TemporaryDirectory()
        self.addCleanup(folder.cleanup)
        self.path = Path(folder.name) / "memory.sqlite3"
        self.windows = SharedMemory(self.path)
        self.android = SharedMemory(self.path)

    def test_reuses_dialogue_across_devices_without_mixing_games(self):
        self.windows.ingest("gta6", [{"source": "Open the door.", "arabic": "افتح الباب."}])
        self.assertEqual("افتح الباب.", self.android.lookup("gta6", "Open  the\ndoor."))
        self.assertIsNone(self.android.lookup("rdr2", "Open the door."))
        self.assertIsNone(self.android.lookup("gta6", "Do not open the door."))

    def test_retries_are_safe_and_conflicts_are_not_reused(self):
        pair = {"source": "Stop.", "arabic": "توقف."}
        self.windows.ingest("gta6", [pair])
        self.windows.ingest("gta6", [pair])
        self.assertEqual("توقف.", self.android.lookup("gta6", "Stop."))
        self.android.ingest("gta6", [{"source": "Stop.", "arabic": "انتهِ."}])
        self.assertIsNone(self.windows.lookup("gta6", "Stop."))

    def test_invalid_batch_does_not_write_other_rows(self):
        with self.assertRaises(ValueError):
            self.windows.ingest("gta6", [
                {"source": "Open the door.", "arabic": "افتح الباب."},
                {"source": "Stop.", "arabic": "Stop.", "key": "unexpected"},
            ])
        self.assertIsNone(self.android.lookup("gta6", "Open the door."))
