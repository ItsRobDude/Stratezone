"""No device, key or installed templates required for the controller's contract tests."""
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest
from unittest.mock import Mock, patch

from tools import deck


STAMP = {"target": "linux", "commit": "1" * 40, "dirty": False, "id": "1111111111-2222222222"}
LOG = "CROWD   20 wrecks still lay there at the end\nCROWD saved r1.json"


def receipt():
    head = dict(commit=STAMP["commit"], dirty=False, run_id="r1", build_id=STAMP["id"], target="linux",
                build="exported", optimized_csharp=True, renderer="forward_plus", lighting="Standard",
                size="1280x800", quick=False, workload=2, warmup_seconds=2, seconds=4)
    rows = []
    for name, count, zoom in deck.SCENARIOS:
        raw = {key: [0.0] * 200 for key in ("script_ms", "simulation_ms", "gpu_ms", "gc_pause_ms")}
        raw["frame_ms"] = [20.0] * 199 + [40.0]
        rows.append(dict(name=name, zoom=zoom, frames=200, units=count, units_after=count,
                         buildings=49 if count == 337 else 9, attackers=[20, 20] if count > 7 else [0, 0],
                         models=count, in_view=count, attacks=100 if count > 7 else 0, samples=raw))
    return {"receipt": head, "rows": rows}


def inspect(data, log=LOG):
    return deck.inspect_result(data, STAMP, "r1", False, "Standard", "forward_plus", log)


class DeckTests(unittest.TestCase):
    def test_all_frames_including_hitches_and_vsync_warning(self):
        result = inspect(receipt(), "WARNING: Falling back to V-Sync mode Enabled.\n" + LOG)
        self.assertTrue(result["vsync_fallback"])
        self.assertEqual(len(result["scenes"]), 12)
        for row in result["scenes"]:
            self.assertEqual(row["max_ms"], 40.0)
            self.assertEqual(row["p99_ms"], 20.0)
            self.assertEqual(row["over_30fps_budget"], 1)
            self.assertAlmostEqual(row["fps"], 200000 / 4020)

    def test_mismatched_build_or_run_fails(self):
        for key, value in (("run_id", "r0"), ("build_id", "stale"), ("optimized_csharp", False),
                           ("renderer", "mobile"), ("target", "windows"), ("quick", True)):
            with self.subTest(key=key), self.assertRaises(ValueError):
                data = receipt()
                data["receipt"][key] = value
                inspect(data)

    def test_short_run_missing_models_and_script_failure(self):
        for change in (lambda d: d["rows"].pop(),
                       lambda d: d["rows"][5].update(models=4),
                       lambda d: d["rows"][5].update(attacks=0),
                       lambda d: d["rows"][0]["samples"]["script_ms"].pop(),
                       lambda d: d["rows"][1]["samples"].update(frame_ms=[2.0] * 200)):
            data = receipt()
            change(data)
            with self.assertRaises(ValueError):
                inspect(data)
        with self.assertRaises(ValueError):
            inspect(receipt(), "SCRIPT ERROR: bad scene\n" + LOG)

    def test_wrong_scenario_zoom_combat_or_wreck_count_fails(self):
        for change in (dict(name="330 fighting, different movement"), dict(zoom=1.0), dict(attackers=[5, 0])):
            with self.subTest(change=change), self.assertRaises(ValueError):
                data = receipt()
                data["rows"][6].update(change)
                inspect(data)
        with self.assertRaises(ValueError):
            inspect(receipt(), LOG.replace("20 wrecks", "19 wrecks"))

    def test_failed_run_restores_play_shortcut(self):
        machine = Mock()
        machine.shell.side_effect = [RuntimeError("Steam launch failed"), "engine log"]
        with TemporaryDirectory() as path:
            with self.assertRaisesRegex(RuntimeError, "Steam launch failed"):
                deck.remote_run(machine, STAMP, "r1", ["--", "--crowd-test"], Path(path), 1)
            machine.shortcut.assert_called_with(STAMP, [])
            self.assertEqual((Path(path) / "r1.log").read_text(), "engine log")

    def test_launch_options_and_proton_path(self):
        import json
        import shlex
        for platform, compat in (("linux", "SteamLinuxRuntime_sniper"), ("windows", "proton-stable")):
            machine = Mock()
            machine.shell.return_value = '{"success":true}'
            stamp = dict(STAMP, target=platform)
            flags = deck.test_args("r1", True, "High", "mobile")
            deck.Deck.shortcut(machine, stamp, flags)
            params = json.loads(shlex.split(machine.shell.call_args.args[0])[-1])
            self.assertEqual(params["settings"]["compat_tool"], compat)
            self.assertEqual(params["argv"][0], f'./{stamp["id"]}/{deck.BINARIES[platform]}')
            self.assertEqual(flags[flags.index("--") + 1:], ["--crowd-test", "--run-id=r1", "--quick", "--high-lighting"])

    def test_paired_ssh_never_uses_password_or_accepts_a_changed_host_key(self):
        with patch.object(deck.Deck, "shell", return_value="Galileo\nVARIANT_ID=steamdeck"):
            device = deck.Deck("steamdeck.local", Path("test-key"))
            self.assertIn("StrictHostKeyChecking=yes", device.command("true"))
            self.assertIn("BatchMode=yes", device.command("true"))
            with self.assertRaises(ValueError):
                deck.Deck("-invalid", Path("test-key"))
