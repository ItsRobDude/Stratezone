"""Exercise the Blender launcher without opening an editor or modifying real art."""
import json
import os
from pathlib import Path
import subprocess
import tempfile
import unittest


LAUNCHER = Path(__file__).resolve().parents[2] / "tools/blender.ps1"


class BlenderLauncherTests(unittest.TestCase):
    def setUp(self):
        temp = tempfile.TemporaryDirectory()
        self.addCleanup(temp.cleanup)
        self.root = Path(temp.name)
        self.exe = self.root / "fake blender.ps1"
        self.exe.write_text("""
if ($args[0] -eq '--version') {
    Write-Output "Blender $env:TEST_VERSION"
    exit 0
}
ConvertTo-Json -InputObject $args | Set-Content -LiteralPath $env:TEST_LOG
exit ([int]$env:TEST_EXIT)
""", encoding="utf-8")
        self.log = self.root / "arguments.json"
        self.source = self.root / "source art.blend"
        self.script = self.root / "check.py"
        self.source.touch()
        self.script.touch()

    def launch(self, version="5.3.1", code=0):
        env = dict(os.environ, BLENDER_EXE=str(self.exe), TEST_VERSION=version,
                   TEST_EXIT=str(code), TEST_LOG=str(self.log),
                   TEST_SOURCE=str(self.source), TEST_SCRIPT=str(self.script),
                   TEST_LAUNCHER=str(LAUNCHER))
        return subprocess.run([
            "pwsh", "-NoProfile", "-Command",
            "& $env:TEST_LAUNCHER -Blend $env:TEST_SOURCE -Script $env:TEST_SCRIPT "
            "-ScriptArgs @('report file.json', '--assert-clear')",
        # Without a console, pwsh writes in the system code page, which may not be UTF-8.
        ], cwd=self.root, env=env, capture_output=True, text=True, encoding="utf-8",
            errors="replace", timeout=20)

    def test_wrong_patch_stops_before_loading_source(self):
        result = self.launch(version="5.3.0")
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("Expected Blender 5.3.1", result.stderr)
        self.assertFalse(self.log.exists())

    def test_source_precedes_script_and_arguments_survive(self):
        result = self.launch()
        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(json.loads(self.log.read_text(encoding="utf-8")), [
            "--background", "--factory-startup", "--disable-autoexec", "--python-exit-code", "1",
            str(self.source), "--python", str(self.script), "--", "report file.json", "--assert-clear",
        ])

    def test_blender_failure_reaches_caller(self):
        result = self.launch(code=9)
        self.assertTrue(self.log.exists())
        self.assertNotEqual(result.returncode, 0)
        self.assertIn("Blender failed running", result.stderr)
