"""Check engine selection through the real launcher without starting Godot."""
import os
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest


ROOT = Path(__file__).resolve().parents[2]


class GodotLauncherTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        (self.root / "game").mkdir()
        (self.root / "tools").mkdir()
        self.launcher = self.root / "tools/godot.ps1"
        shutil.copyfile(ROOT / "tools/godot.ps1", self.launcher)
        self.project = self.root / "game/Stratezone.csproj"
        self.project.write_text('<Project Sdk="Godot.NET.Sdk/4.7.0" />', encoding="utf-8")
        self.exe = self.root / "fixture godot.ps1"
        self.exe.write_text("""
if ($args[0] -ne '--version') { throw 'Expected version probe only' }
Write-Output $env:TEST_GODOT_VERSION
exit ([int]$env:TEST_PROBE_EXIT)
""", encoding="utf-8")

    def probe(self, version, code=0):
        env = dict(os.environ, GODOT_EXE=str(self.exe), TEST_GODOT_VERSION=version,
                   TEST_PROBE_EXIT=str(code))
        return subprocess.run(
            ["pwsh", "-NoProfile", "-File", str(self.launcher), "-Which"],
            # Without a console, pwsh writes in the system code page, which may not be UTF-8.
            cwd=self.root, env=env, text=True, encoding="utf-8", errors="replace",
            stdout=subprocess.PIPE, stderr=subprocess.STDOUT, timeout=20,
        )

    def test_stable_patch_versions_and_sdk_are_reported_separately(self):
        for release in ("4.7", "4.7.0", "4.7.2", "4.7.10"):
            with self.subTest(release=release):
                version = release + ".stable.mono.official.fixture"
                result = self.probe(version)
                self.assertEqual(result.returncode, 0, result.stdout)
                self.assertIn(f"Godot: {self.exe}", result.stdout)
                self.assertIn(f"Version: {version} (pin: Godot.NET.Sdk 4.7.0)", result.stdout)

    def test_newer_series_require_review_even_with_explicit_override(self):
        for release in ("4.8", "4.10.1", "5.0"):
            with self.subTest(release=release):
                result = self.probe(release + ".stable.mono.official.fixture")
                self.assertEqual(result.returncode, 2, result.stdout)
                self.assertIn("compatibility review", result.stdout)

    def test_old_prerelease_non_mono_and_malformed_versions_are_rejected(self):
        for version in ("4.6.9.stable.mono.official", "4.7.2.rc1.mono.official",
                        "4.7.2.stable.official", "4.70.stable.mono.official",
                        "4.7.2.1.stable.mono.official"):
            with self.subTest(version=version):
                result = self.probe(version)
                self.assertEqual(result.returncode, 2, result.stdout)

    def test_failed_probe_is_rejected_even_with_valid_output(self):
        result = self.probe("4.7.2.stable.mono.official", code=1)
        self.assertEqual(result.returncode, 2, result.stdout)

    def test_sdk_edit_cannot_silently_approve_a_new_series(self):
        self.project.write_text('<Project Sdk="Godot.NET.Sdk/4.8.0" />', encoding="utf-8")
        result = self.probe("4.8.stable.mono.official")
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("outside the reviewed", result.stdout)
