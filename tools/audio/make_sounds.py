"""Makes the game's sound effects with ElevenLabs. See docs/sound-effects.md.

  python tools/audio/make_sounds.py make tank_gun --takes 3   new takes under artifacts/sound/takes, measured and named
  python tools/audio/make_sounds.py keep tank_gun 2 1         trims take 2 into the game as tank_gun.1.wav
  python tools/audio/make_sounds.py check                     measures and names every sound in the game

The key comes from the environment variable ELEVENLABS_API_KEY and is never written anywhere.
Every take costs about 11 credits a second.
"""
import argparse, concurrent.futures, io, json, os, pathlib, sys, urllib.error, urllib.request, uuid, wave
import numpy as np

ROOT = pathlib.Path(__file__).resolve().parents[2]
TAKES = ROOT / "artifacts/sound/takes"
GAME = ROOT / "game/assets/audio/sfx"
MODEL = "eleven_text_to_sound_v3"
SHOT, LOOP, AIR = "shot", "loop", "air"

# name: (kind, seconds to make, seconds to keep, what it should sound like)
SOUNDS = {
    "rifle": (SHOT, 2.5, 1.9, "Punchy assault rifle gunshot for a war video game, one shot, powerful low-end kick, crisp crack, short tail"),
    "pistol": (SHOT, 1.5, 1.2, "One gunshot from a heavy military pistol for a war video game, punchy bang with body, short tail, outdoors"),
    "energy_cannon": (SHOT, 2.0, 1.7, "Shoulder-fired energy cannon firing once for a war video game, sharp electric snap, heavy plasma thump, short crackling tail"),
    "gun_tower": (SHOT, 1.5, 1.2, "Heavy machine gun turret firing one very short burst for a war video game, deep, punchy, mechanical, outdoors"),
    "rocket_launch": (SHOT, 2.0, 1.8, "Rocket launched from a turret for a war video game, hard ignition blast, then a fast whoosh flying away"),
    "tank_gun": (SHOT, 2.5, 2.4, "Main battle tank cannon firing once, enormous sharp crack and a massive deep boom, shockwave, long rolling echo across open fields"),
    "shell_explosion": (SHOT, 2.5, 2.3, "Artillery shell exploding on dirt, deep boom, clods of earth and small stones raining down"),
    "vehicle_explosion": (SHOT, 3.5, 3.2, "Armored vehicle blowing up, fiery explosion with torn metal, pieces of metal clanging down"),
    "tower_falls": (SHOT, 3.0, 2.8, "Small steel tower blown up, sharp explosion, metal frame crashing to the ground, debris"),
    "building_falls": (SHOT, 4.0, 3.9, "Row of quick explosions, then a steel and concrete military building collapsing, metal groaning, debris settling"),
    "bridge_falls": (SHOT, 4.5, 4.4, "Concrete road bridge blown up and falling into a lake, deep explosions, breaking concrete, big splashes"),
    "building_placed": (SHOT, 2.0, 1.8, "Heavy prefabricated steel building module dropped into place, deep metal thud, clamps locking, short hydraulic hiss"),
    "click": (SHOT, 1.0, 0.3, "Small mechanical switch pressed once, solid low click, dry, studio recording"),
    "beep": (SHOT, 1.0, 0.3, "Soft low electronic blip of a military computer console confirming a button press, short, clean, no hiss"),
    "tank_engine": (LOOP, 6.0, 6.0, "Big twelve-cylinder diesel engine of a battle tank, gritty growl with clearly audible piston knock and rattle, constant driving speed, never changes"),
    "tank_tracks": (LOOP, 6.0, 6.0, "Steel tank tracks rolling, bright metallic clatter and squeaking of track links, no engine, constant speed, never changes"),
    "rover_engine": (LOOP, 6.0, 6.0, "Small four-cylinder off-road buggy engine revving at a constant high speed, bright raspy buzz with tire noise on dirt, never changes"),
    "footstep_light": (SHOT, 0.8, 0.26, "One single footstep of an army boot running on dry grass and dirt, soft short thud with a little crunch, close, dry recording"),
    "footstep_heavy": (SHOT, 0.8, 0.36, "One single heavy footstep of a soldier in thick metal armor on dirt, deep thump with a short clank of armor plates, close, dry recording"),
    "fire": (LOOP, 6.0, 6.0, "Large fire burning in a building, steady low roar and crackling, constant, no voices"),
    "welding": (LOOP, 5.0, 5.0, "Close recording of an arc welder on steel, bright sizzling and crackling the whole time, even and constant"),
    "energy_wall": (LOOP, 5.0, 5.0, "Electric energy barrier humming, low steady buzz with a faint crackle, constant"),
    "meadow": (AIR, 12.0, 12.0, "Open meadow by day, soft wind in tall grass, a few distant birds, calm, no people, no traffic"),
    "forest": (AIR, 12.0, 12.0, "Pine forest by day, steady wind in the treetops, a distant bird now and then, no people, no traffic"),
    "lake": (AIR, 12.0, 12.0, "Calm lake shore, small waves lapping on stones, light breeze, constant, no birds, no people"),
}
# These are nearly all deep bass, which small speakers leave out. Driving them too hard adds the punch that is heard anywhere.
DRIVEN = {"tank_gun": 3.5, "shell_explosion": 3}
RATE = {SHOT: 48000, LOOP: 32000, AIR: 32000}


def ask(path, body, content_type):
    key = os.environ.get("ELEVENLABS_API_KEY", "").strip()
    if not key: sys.exit("Set ELEVENLABS_API_KEY first.")
    request = urllib.request.Request("https://api.elevenlabs.io" + path, body, {"xi-api-key": key, "Content-Type": content_type})
    try: return urllib.request.urlopen(request, timeout=240)
    except urllib.error.HTTPError as error: sys.exit(f"{path}: {error.code} {error.read()[:300].decode('utf-8', 'replace')}")


def read(path):
    with wave.open(str(path)) as file:
        data = np.frombuffer(file.readframes(file.getnframes()), "<i2").reshape(-1, file.getnchannels())
        return data / 32768, file.getframerate()


def write(path, sound, rate):
    path.parent.mkdir(parents=True, exist_ok=True)
    with wave.open(str(path), "wb") as file:
        file.setnchannels(sound.shape[1]); file.setsampwidth(2); file.setframerate(rate)
        file.writeframes((np.clip(sound, -1, 1) * 32767).astype("<i2").tobytes())


def loudest(sound, rate):
    """The loudest twentieth of a second."""
    window = rate // 20
    mono = np.concatenate([sound.mean(1), np.zeros(window)]) ** 2
    return np.sqrt(np.max(np.convolve(mono, np.ones(window) / window, "valid")))


def heard(path):
    """What a listening model calls it. A guess: it also calls some good short sounds "laughs"."""
    boundary = uuid.uuid4().hex
    sound, rate = read(path)
    buffer = io.BytesIO()
    with wave.open(buffer, "wb") as file:
        file.setnchannels(1); file.setsampwidth(2); file.setframerate(rate)
        mono = np.concatenate([sound.mean(1), np.zeros(rate)])
        file.writeframes((mono / max(np.abs(mono).max(), 1e-6) * 0.7 * 32767).astype("<i2").tobytes())
    parts = [f'--{boundary}\r\nContent-Disposition: form-data; name="{name}"\r\n\r\n{value}\r\n'.encode()
             for name, value in (("model_id", "scribe_v1"), ("tag_audio_events", "true"), ("language_code", "en"))]
    parts += [f'--{boundary}\r\nContent-Disposition: form-data; name="file"; filename="a.wav"\r\nContent-Type: audio/wav\r\n\r\n'.encode(),
              buffer.getvalue(), f"\r\n--{boundary}--\r\n".encode()]
    return json.load(ask("/v1/speech-to-text", b"".join(parts), f"multipart/form-data; boundary={boundary}")).get("text", "")


def describe(path, listen=True):
    sound, rate = read(path)
    mono = sound.mean(1)
    peak = np.abs(sound).max()
    start = np.argmax(np.abs(mono) > np.abs(mono).max() * 0.08) / rate * 1000
    power = np.abs(np.fft.rfft(mono)) ** 2
    pitch = np.fft.rfftfreq(len(mono), 1 / rate)
    share = [power[(pitch >= low) & (pitch < high)].sum() / power.sum() for low, high in ((0, 150), (150, 600), (600, 3000), (3000, 24000))]
    tenths = [20 * np.log10(np.sqrt((part ** 2).mean()) / peak + 1e-6) for part in np.array_split(mono, 10)]
    return (f"{path.stem:20s} {len(mono) / rate:5.2f} s  peak {peak:.2f}  clipped {(np.abs(sound) > 0.999).sum():5d}  starts {start:4.0f} ms  "
            f"bass/low/mid/high {'/'.join(f'{part * 100:.0f}' for part in share):12s}  over time {' '.join(f'{level:.0f}' for level in tenths)}  {heard(path) if listen else ''}")


def make(name, takes):
    kind, seconds, _, words = SOUNDS[name]
    # After the highest number, not after the count: a take that failed leaves a gap.
    first = max((int(path.name.split(".")[1]) for path in TAKES.glob(f"{name}.*.wav")), default=0) + 1

    def one(take):
        body = {"text": words, "duration_seconds": seconds, "loop": kind != SHOT, "prompt_influence": 0.4, "model_id": MODEL}
        data = ask(f"/v1/sound-generation?output_format=pcm_{RATE[kind]}", json.dumps(body).encode(), "application/json").read()
        path = TAKES / f"{name}.{take}.wav"
        write(path, np.frombuffer(data, "<i2").reshape(-1, 2) / 32768, RATE[kind])
        return describe(path)
    with concurrent.futures.ThreadPoolExecutor(3) as pool:
        for line in pool.map(one, range(first, first + takes)): print(line, flush=True)


def steady(sound, rate):
    """An engine that swells in the file would swell in the game every few seconds."""
    window = np.hanning(rate // 2)
    power = np.fft.irfft(np.fft.rfft(sound.mean(1) ** 2) * np.fft.rfft(np.roll(np.pad(window / window.sum(), (0, len(sound) - len(window))), -len(window) // 2)), len(sound))
    level = np.sqrt(np.maximum(power, 1e-9))
    return sound * np.clip(np.sqrt((level ** 2).mean()) / level, 0.25, 4)[:, None]


def keep(name, take, version):
    kind, _, seconds, _ = SOUNDS[name]
    sound, rate = read(TAKES / f"{name}.{take}.wav")
    # The game places a sound left or right by itself, which needs one channel. Only the background stays wide.
    if kind != AIR: sound = sound.mean(1, keepdims=True)
    if kind == LOOP: sound = steady(sound, rate)
    if kind == SHOT:
        level = np.abs(sound[:, 0])
        start = max(0, int(np.argmax(level > level.max() * 0.08)) - rate // 500)
        sound = sound[start:start + int(seconds * rate)].copy()
        rise, fall = rate // 1000, int(len(sound) * 0.35)
        sound[:rise] *= np.linspace(0, 1, rise)[:, None]
        sound[-fall:] *= np.linspace(1, 0, fall)[:, None] ** 2
    if name in DRIVEN: sound = np.tanh(sound / np.abs(sound).max() * DRIVEN[name])
    # Equally loud files. How loud each one is in the game is in SoundBank.cs.
    sound *= min((0.25 if kind == SHOT else 0.12) / loudest(sound, rate), 0.95 / np.abs(sound).max())
    path = GAME / f"{name}.{version}.wav"
    write(path, sound, rate)
    # This take was listened to when it was made, so nothing here needs the paid service.
    print("kept", describe(path, listen=False))


if __name__ == "__main__":
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    jobs = parser.add_subparsers(dest="job", required=True)
    job = jobs.add_parser("make"); job.add_argument("names", nargs="+", choices=SOUNDS); job.add_argument("--takes", type=int, default=3)
    job = jobs.add_parser("keep"); job.add_argument("name", choices=SOUNDS); job.add_argument("take", type=int); job.add_argument("version", type=int, nargs="?", default=1)
    jobs.add_parser("check")
    options = parser.parse_args()
    if options.job == "make":
        for wanted in options.names: make(wanted, options.takes)
    elif options.job == "keep": keep(options.name, options.take, options.version)
    else:
        for path in sorted(GAME.glob("*.wav")): print(describe(path))
