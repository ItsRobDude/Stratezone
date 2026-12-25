"""Build, deploy and measure Stratezone through a paired SteamOS Devkit Client."""
import argparse
import hashlib
import json
import math
import os
from pathlib import Path
import re
import shlex
import shutil
import subprocess
import sys
import tarfile
import time
import uuid

ROOT = Path(__file__).resolve().parents[1]
OUT = ROOT / "artifacts/deck"
LAUNCHER = ["pwsh", "-NoProfile", "-File", "tools/godot.ps1", "-Check", "-TimeoutSeconds", "900"]
BINARIES = {"linux": "Stratezone.x86_64", "windows": "Stratezone.exe"}
# Workload 2 in game/scripts/presentation/studies/crowd_test.gd. Seven units
# belong to First Landing. Check each row before comparing runs by position.
SCENARIOS = (
    ("mission start", 7, 1.0),
    ("mission start, scrolling", 7, 1.0),
    ("40 fighting", 47, 0.55),
    ("112 fighting", 119, 0.55),
    ("112 fighting, normal zoom", 119, 1.0),
    ("330 fighting", 337, 0.55),
    ("330 fighting, scrolling", 337, 0.55),
    ("330 fighting, mouse moving", 337, 0.55),
    ("330 fighting, normal zoom", 337, 1.0),
    ("330 fighting, all on fire", 337, 0.55),
    ("the same, normal zoom", 337, 1.0),
    ("330 fighting, 20 wrecks", 337, 0.55),
)


def read_json(path):
    return json.loads(path.read_text(encoding="utf-8-sig"))


def save_json(path, value):
    path.write_text(json.dumps(value, indent=2) + "\n", encoding="utf-8")


def output(*args):
    # Valve's RPC helper logs its private Steam IPC URL on stderr.
    return subprocess.check_output(args, cwd=ROOT, text=True, encoding="utf-8", errors="replace",
                                   stderr=subprocess.PIPE, timeout=60).strip()


def checked_godot(args, log):
    with log.open("wb") as stream:
        proc = subprocess.run(LAUNCHER + args, cwd=ROOT, stdout=stream, stderr=subprocess.STDOUT, timeout=930)
    if proc.returncode:
        raise RuntimeError(f"Godot failed. See {log}")


def build(target):
    commit = output("git", "rev-parse", "HEAD")
    build_id = commit[:10] + "-" + uuid.uuid4().hex[:10]
    folder = OUT / "builds" / target / build_id
    folder.mkdir(parents=True)
    exe = folder / BINARIES[target]
    log = folder.with_suffix(".log")
    print(f"Exporting {target} to {folder}", flush=True)
    checked_godot(["-ExportPreset", "Deck " + target.title(), "-ExportPath", str(exe)], log)
    data = list(folder.glob("data_Stratezone_*/Stratezone.dll"))
    if not (exe.is_file() and exe.with_suffix(".pck").is_file() and len(data) == 1):
        raise RuntimeError(f"Missing game, pack or managed assembly. See {log}")
    stamp = {"commit": commit, "dirty": bool(output("git", "status", "--porcelain")),
             "target": target, "id": build_id}
    save_json(folder / "build.json", stamp)
    files = sorted(p for p in folder.rglob("*") if p.is_file())
    with (folder / "SHA256SUMS").open("w", encoding="utf-8", newline="\n") as manifest:
        for path in files:
            with path.open("rb") as f:
                digest = hashlib.file_digest(f, "sha256").hexdigest()
            manifest.write(f"{digest}  {path.relative_to(folder).as_posix()}\n")
    save_json(folder.parent / "latest.json", stamp)
    return stamp


def latest(target):
    parent = OUT / "builds" / target
    stamp = read_json(parent / "latest.json")
    if stamp["target"] != target or not re.fullmatch(r"[a-f0-9]{10}-[a-f0-9]{10}", stamp["id"]):
        raise ValueError("Invalid build identity")
    folder = parent / stamp["id"]
    if read_json(folder / "build.json") != stamp:
        raise ValueError("Build stamp mismatch")
    return folder, stamp


class Deck:
    """Use Valve's local key and the host key already pinned for the paired Deck."""

    def __init__(self, host, key=None, first_contact=False):
        if not host or not re.fullmatch(r"[A-Za-z0-9][A-Za-z0-9.-]*", host):
            raise ValueError("Use --host with your paired Deck's hostname or IPv4 address")
        key = key or Path(os.environ["LOCALAPPDATA"]) / "steamos-devkit/steamos-devkit/devkit_rsa"
        self.address = "deck@" + host
        policy = "accept-new" if first_contact else "yes"
        self.options = ["-o", "IdentitiesOnly=yes", "-o", "BatchMode=yes",
                        "-o", "StrictHostKeyChecking=" + policy, "-o", "ConnectTimeout=10", "-i", str(key)]
        status = self.shell("cat /sys/class/dmi/id/product_name; grep '^VARIANT_ID=' /etc/os-release")
        if "VARIANT_ID=steamdeck" not in status:
            raise RuntimeError("This host did not identify itself as Steam Deck")
        self.model = status.splitlines()[0]
        print(f"Steam Deck {self.model} connected", flush=True)

    def command(self, command):
        return ["ssh", *self.options, self.address, command]

    def shell(self, command):
        return output(*self.command(command))

    def status(self):
        data = json.loads(self.shell("python3 devkit-utils/steamos-get-status --json"))
        charge = self.shell("cat /sys/class/power_supply/BAT*/capacity /sys/class/power_supply/BAT*/status")
        return {"model": self.model, "battery": charge.splitlines(),
                **{k: data.get(k) for k in ("os_name", "os_version", "session_status", "steam_status")}}

    def require_install(self, stamp):
        command = f"cd {remote_path(stamp)} && sha256sum --quiet -c SHA256SUMS && cat build.json"
        if json.loads(self.shell(command)) != stamp:
            raise ValueError("The installed build does not match the PC. Run deploy.")

    def utils(self, path=None):
        if self.shell("test -f devkit-utils/steam-devkit-rpc && echo installed || echo missing") == "installed":
            return
        if not path or not (path / "steam-devkit-rpc").is_file() or path.name != "devkit-utils":
            raise ValueError("Select the installed SteamOSDevkitClient/windows-client/devkit-utils with --utils")
        subprocess.run(["scp", *self.options, "-r", str(path), self.address + ":./"], check=True, timeout=90)

    def install(self, folder, stamp, utils=None):
        self.utils(utils)
        root = remote_path(stamp)
        ready = self.shell(f"test -f {root}/SHA256SUMS && echo yes || echo no")
        if ready != "yes":
            # Stream only the manifest's package files. Local benchmark results stay on this PC.
            print(f"Transferring {root}", flush=True)
            with subprocess.Popen(self.command(f"mkdir -p {root} && tar -xf - -C {root}"), stdin=subprocess.PIPE) as proc:
                with proc.stdin, tarfile.open(fileobj=proc.stdin, mode="w|") as archive:
                    manifest = folder / "SHA256SUMS"
                    for line in manifest.read_text(encoding="utf-8").splitlines():
                        _, name = line.split("  ", 1)
                        src = (folder / name).resolve()
                        if not src.is_relative_to(folder.resolve()) or not src.is_file():
                            raise ValueError(f"Invalid package entry {name}")
                        archive.add(src, arcname=src.relative_to(folder).as_posix(), recursive=False)
                    archive.add(manifest, arcname="SHA256SUMS")
                if proc.wait(timeout=90):
                    raise RuntimeError("Upload failed")
        exe = BINARIES[stamp["target"]]
        self.shell(f"cd {root} && sha256sum --quiet -c SHA256SUMS && chmod +x {exe} && mkdir -p results")
        self.shortcut(stamp, [])

    def shortcut(self, stamp, args):
        title = game_id(stamp)
        proton = stamp["target"] == "windows"
        params = {
            "gameid": title, "directory": "/home/deck/devkit-game/" + title,
            "argv": [f'./{stamp["id"]}/{BINARIES[stamp["target"]]}', *args],
            "env": {}, "force_appid": "", "lepton_args": "",
            "settings": {"steam_play": "1" if proton else "0",
                         "compat_tool": "proton-stable" if proton else "SteamLinuxRuntime_sniper"},
        }
        result = json.loads(self.shell("python3 devkit-utils/steam-client-create-shortcut --parms " +
                                       shlex.quote(json.dumps(params))))
        if "success" not in result:
            raise RuntimeError(result)
        print(f"Registered {title} in Steam", flush=True)


def game_id(stamp):
    return "StratezoneLinux" if stamp["target"] == "linux" else "StratezoneProton"


def remote_path(stamp):
    return f'devkit-game/{game_id(stamp)}/{stamp["id"]}'


def test_args(run_id, quick, lighting, renderer):
    flags = ["--audio-driver", "Dummy", "--rendering-method", renderer, "--", "--crowd-test", "--run-id=" + run_id]
    if quick:
        flags.append("--quick")
    if lighting != "Standard":
        flags.append("--" + lighting.lower() + "-lighting")
    return flags


def remote_run(deck, stamp, run_id, flags, destination, timeout):
    title = game_id(stamp)
    remote = remote_path(stamp) + "/results/" + run_id
    absolute = "/home/deck/" + remote + ".log"
    logfile = ("Z:" if stamp["target"] == "windows" else "") + absolute
    try:
        deck.shortcut(stamp, ["--log-file", logfile, *flags])
        print(f"Starting {title} through Steam ({run_id})", flush=True)
        print(deck.shell("python3 devkit-utils/steam-devkit-rpc run-game gameid=" + title))
        deadline = time.monotonic() + timeout
        while deck.shell(f"test -s {remote}.json && echo done || echo waiting") != "done":
            if time.monotonic() > deadline:
                raise TimeoutError(f"Steam did not complete {run_id} within {timeout}s")
            time.sleep(3)
        # Allow the final audio drain and engine shutdown before reading the log.
        time.sleep(2)
        files = [deck.address + ":" + remote + suffix for suffix in [".json", ".png", "_wrecks.png"]]
        subprocess.run(["scp", *deck.options, *files, str(destination)], check=True, timeout=120)
    finally:
        # Normal play must be the default when the owner next opens the library entry.
        try:
            deck.shortcut(stamp, [])
        finally:
            log = deck.shell(f"if test -f {remote}.log; then cat {remote}.log; fi")
            (destination / (run_id + ".log")).write_text(log, encoding="utf-8")


def inspect_result(data, stamp, run_id, quick, lighting, renderer, log):
    head, rows = data["receipt"], data["rows"]
    required = {"run_id": run_id, "commit": stamp["commit"], "dirty": stamp["dirty"],
                "build_id": stamp["id"], "target": stamp["target"], "build": "exported",
                "optimized_csharp": True, "renderer": renderer, "lighting": lighting,
                "size": "1280x800", "quick": quick, "workload": 2,
                "warmup_seconds": 0.2 if quick else 2, "seconds": 0.4 if quick else 4}
    for key, value in required.items():
        if head.get(key) != value:
            raise ValueError(f"Unexpected {key}: {head.get(key)!r}, expected {value!r}")
    if "CROWD saved " not in log or re.search(
            r"(?im)^\s*(?:ERROR:|SCRIPT ERROR|USER ERROR|Unhandled exception|No loader found for resource|System\.[\w.]*Exception)", log):
        raise ValueError("Incomplete or failed engine log")
    if len(rows) != len(SCENARIOS) or "CROWD   20 wrecks still lay there at the end" not in log:
        raise ValueError("Expected all 12 scenarios and 20 surviving wrecks for workload 2")
    summary = []
    for row, (name, expected, zoom) in zip(rows, SCENARIOS, strict=True):
        if row["name"].strip() != name or not math.isclose(row["zoom"], zoom, abs_tol=1e-6):
            raise ValueError(f"Expected {name} at {zoom}x zoom, got {row['name']} at {row['zoom']}x")
        n, samples = row["frames"], row["samples"]
        if (row["units"] != expected or row["units_after"] != expected or
                row["buildings"] != (49 if expected == 337 else 9) or
                row["models"] < row["in_view"] or row["in_view"] < expected - 7 or
                not quick and expected > 7 and (row["attacks"] <= 0 or min(row["attackers"]) <= 0)):
            raise ValueError(f"Unexpected unit, building, combat or model count in {row['name']}")
        for key in ("frame_ms", "script_ms", "simulation_ms", "gpu_ms", "gc_pause_ms"):
            values = samples[key]
            if n < 1 or len(values) != n or any(not math.isfinite(v) or v < 0 for v in values):
                raise ValueError(f"Bad {key} samples in {row['name']}")
        frames = sorted(samples["frame_ms"])
        if sum(frames) < required["seconds"] * 1000 - 0.01:
            raise ValueError(f"Short measurement in {row['name']}")
        summary.append({"scene": row["name"], "frames": n, "fps": 1000 * n / sum(frames),
                        "p99_ms": frames[math.ceil(.99 * n) - 1], "max_ms": frames[-1],
                        "over_25_ms": sum(v > 25 for v in frames),
                        "over_30fps_budget": sum(v > 1000 / 30 for v in frames),
                        "gc_peak_ms": max(samples["gc_pause_ms"])})
    return {"receipt": head, "vsync_fallback": "Falling back to V-Sync mode Enabled" in log,
            "scenes": summary}


def report(destination, stamp, run_id, quick, lighting, renderer):
    for suffix in (".png", "_wrecks.png"):
        with (destination / (run_id + suffix)).open("rb") as file:
            if file.read(24) != b"\x89PNG\r\n\x1a\n\0\0\0\rIHDR\0\0\x05\0\0\0\x03\x20":
                raise ValueError(f"Expected a 1280x800 screenshot for {run_id}{suffix}")
    log = (destination / (run_id + ".log")).read_text(encoding="utf-8", errors="replace")
    result = inspect_result(read_json(destination / (run_id + ".json")),
                            stamp, run_id, quick, lighting, renderer, log)
    save_json(destination / "summary.json", result)
    if result["vsync_fallback"]:
        print("The display forced V-Sync on despite Godot reporting the requested setting.")
    if quick:
        print("Quick run verified. Timings are for smoke testing only.")
    else:
        print(f"{'Scenario':31s} {'FPS':>6s} {'P99 ms':>8s} {'Max ms':>8s} {'>33.3 ms':>9s}")
        for row in result["scenes"]:
            print(f"{row['scene']:31s} {row['fps']:6.1f} {row['p99_ms']:8.2f} "
                  f"{row['max_ms']:8.2f} {row['over_30fps_budget']:9d}")
    print(f"Results in {destination}")


def local_run(folder, run_id, flags, destination):
    game = str(folder / BINARIES["windows"])
    engine, user = flags[:flags.index("--")], flags[flags.index("--") + 1:]
    checked_godot(["-ExportedGame", game, "-UserArgsJson", json.dumps(user), *engine],
                  destination / (run_id + ".log"))
    for suffix in (".json", ".png", "_wrecks.png"):
        shutil.copy2(folder / "results" / (run_id + suffix), destination)


def benchmark(deck, target, quick, lighting, renderer, timeout):
    folder, stamp = latest(target)
    run_id = "run_" + time.strftime("%Y%m%d_%H%M%S", time.gmtime()) + "_" + uuid.uuid4().hex[:6]
    destination = OUT / "results" / run_id
    destination.mkdir(parents=True)
    flags = test_args(run_id, quick, lighting, renderer)
    if deck:
        status = deck.status()
        save_json(destination / "device.json", status)
        print(f"Session: {status['session_status']}. Compare runs from the same session type.")
        deck.require_install(stamp)
        remote_run(deck, stamp, run_id, flags, destination, timeout)
    else:
        local_run(folder, run_id, flags, destination)
    report(destination, stamp, run_id, quick, lighting, renderer)


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("action", choices=["setup", "status", "build", "check", "deploy", "bench", "play"])
    parser.add_argument("--target", choices=["linux", "windows", "both"], help="Default linux, or windows for check")
    parser.add_argument("--host", default=os.getenv("STRATEZONE_DECK"), help="Paired Steam Deck IP or hostname")
    parser.add_argument("--key", type=Path, help="Override Valve's default Windows SSH key location")
    parser.add_argument("--utils", type=Path, help="SteamOSDevkitClient/windows-client/devkit-utils")
    parser.add_argument("--renderer", choices=["forward_plus", "mobile"], default="forward_plus")
    parser.add_argument("--lighting", choices=["Standard", "High", "Ultra"], default="Standard")
    parser.add_argument("--timeout", type=int, default=420, help="Seconds to wait for each remote benchmark")
    parser.add_argument("--quick", action="store_true", help="Smoke only, runs all scenes with shorter measurement windows")
    args = parser.parse_args()
    target = args.target or ("windows" if args.action == "check" else "linux")
    if args.action == "check" and target != "windows":
        parser.error("PC check runs the Windows export")
    if args.action == "play" and target == "both":
        parser.error("Launch one title at a time")
    if args.timeout <= 0:
        parser.error("Use a positive timeout")
    config = OUT / "device.json"
    deck = None
    if args.action not in ("build", "check"):
        host = args.host or (read_json(config)["host"] if config.is_file() else None)
        if args.action == "setup" and not args.host:
            parser.error("After pairing, specify --host for the Deck you confirmed")
        deck = Deck(host, args.key, first_contact=args.action == "setup")
        if args.action == "setup":
            deck.utils(args.utils)
            OUT.mkdir(parents=True, exist_ok=True)
            save_json(config, {"host": host})
        if args.action in ("setup", "status"):
            print(json.dumps(deck.status(), indent=2))
            return
    for platform in BINARIES if target == "both" else [target]:
        if args.action == "build":
            build(platform)
        elif args.action == "deploy":
            deck.install(*latest(platform), args.utils)
        elif args.action == "play":
            _, stamp = latest(platform)
            deck.require_install(stamp)
            deck.shortcut(stamp, [])
            print(deck.shell("python3 devkit-utils/steam-devkit-rpc run-game gameid=" + game_id(stamp)))
        else:
            benchmark(deck, platform, args.quick, args.lighting, args.renderer, args.timeout)


if __name__ == "__main__":
    try:
        main()
    except (ValueError, KeyError, OSError, RuntimeError, subprocess.SubprocessError) as error:
        print(f"Deck pipeline failed: {error}", file=sys.stderr)
        sys.exit(1)
