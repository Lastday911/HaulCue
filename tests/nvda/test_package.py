"""Validate the actual installable archive, not just the source directory."""

import configparser
import hashlib
from pathlib import Path
import subprocess
import unittest
import zipfile


ROOT = Path(__file__).resolve().parents[2]
SOURCE = ROOT / "nvda" / "haulcueDrivingKeys"
PACKAGE = ROOT / "out" / "nvda" / "haulcueDrivingKeys-0.1.0-dev.2.nvda-addon"
EXPECTED_ENTRIES = {
    "appModules/eurotrucks2.py",
    "globalPlugins/haulcueStartup.py",
    "doc/de/readme.html",
    "doc/en/readme.html",
    "manifest.ini",
    "RELEASE-NOTICE.txt",
    "LICENSE.txt",
}


class AddonPackageTests(unittest.TestCase):
    def test_archive_contains_only_reviewed_sources_and_docs(self):
        with zipfile.ZipFile(PACKAGE) as archive:
            self.assertEqual(EXPECTED_ENTRIES, set(archive.namelist()))
            self.assertEqual(len(EXPECTED_ENTRIES), len(archive.namelist()))
            self.assertIsNone(archive.testzip())
            for entry in EXPECTED_ENTRIES:
                with self.subTest(entry=entry):
                    self.assertEqual((SOURCE / entry).read_bytes(), archive.read(entry))
            compile(archive.read("appModules/eurotrucks2.py"), "eurotrucks2.py", "exec")
            compile(archive.read("globalPlugins/haulcueStartup.py"), "haulcueStartup.py", "exec")

    def test_archive_carries_the_unchanged_mit_license_of_the_repository(self):
        with zipfile.ZipFile(PACKAGE) as archive:
            self.assertEqual((ROOT / "LICENSE").read_bytes(), archive.read("LICENSE.txt"))

    def test_manifest_targets_only_the_reviewed_nvda_api(self):
        with zipfile.ZipFile(PACKAGE) as archive:
            parser = configparser.ConfigParser()
            parser.read_string("[addon]\n" + archive.read("manifest.ini").decode("utf-8"))
        values = parser["addon"]
        self.assertEqual("haulcueDrivingKeys", values["name"])
        self.assertEqual("0.1.0-dev.2", values["version"])
        self.assertEqual("2026.2", values["minimumNVDAVersion"])
        self.assertEqual("2026.2", values["lastTestedNVDAVersion"])
        self.assertEqual("readme.html", values["docFileName"])
        for key in ("author", "summary", "description"):
            self.assertTrue(values[key].strip('"'))

    def test_two_builds_produce_identical_bytes_and_correct_sha256(self):
        original = PACKAGE.read_bytes()
        subprocess.run(["pwsh", "-NoProfile", "-File", str(ROOT / "scripts" / "Build-NvdaAddon.ps1")],
                       cwd=ROOT, check=True, capture_output=True)
        self.assertEqual(original, PACKAGE.read_bytes())
        recorded = Path(str(PACKAGE) + ".sha256").read_text(encoding="utf-8").split()[0]
        self.assertEqual(hashlib.sha256(original).hexdigest().upper(), recorded)


if __name__ == "__main__":
    unittest.main()
