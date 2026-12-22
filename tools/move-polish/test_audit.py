import tempfile
import unittest
from pathlib import Path
import audit


class AuditTests(unittest.TestCase):
    def test_bad_grid(self):
        for change in ({"columns": 0}, {"columns": 64, "rows": 3}, {"fps": 61}, {"files": []}):
            with self.assertRaises(ValueError):
                audit.grid({"files": ["sample.png"], **change})

    def test_escape_missing_corrupt_and_duplicate(self):
        with tempfile.TemporaryDirectory() as temp:
            root = Path(temp)
            pack = root / "pack"
            pack.mkdir()
            (root / "outside.png").write_bytes(b"outside")
            for path in ("../outside.png", "missing.png", "bad.wav"):
                with self.assertRaises(ValueError):
                    audit.local(pack, path, ".png")
            bad = pack / "bad.png"
            bad.write_bytes(b"invalid")
            with self.assertRaises(OSError):
                audit.inspect_file(bad)
            with self.assertRaises(ValueError):
                audit.unique([("test", 1), ("test", 2)])

    def test_missing_required_keys(self):
        with tempfile.TemporaryDirectory() as temp:
            pack = Path(temp)
            (pack / "asset_manifest.json").write_text('{"meta":{"version":2}}')
            errors = audit.audit(pack, audit.ROOT / "data")["errors"]
            self.assertIn("sprites/absol:shiny/back/idle: missing key", errors)
            self.assertIn("fx/impact: missing key", errors)
            self.assertIn("cries/absol: missing key", errors)


if __name__ == "__main__":
    unittest.main()
