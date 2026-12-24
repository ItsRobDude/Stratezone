# Sound Effects

What the player hears apart from voices, how the sounds are made, and which files are AI-made. Voices are in
[voice lines](voice-lines.md). There is no music yet.

## Rules

- Nothing in the black fog makes a sound. Nothing starts that the player could not know about.
- A sound comes from its place on the map: left or right, and quieter the farther it is off the screen. Rifles carry
  14 m past the edge, tank guns 30 m, a falling building 40 m.
- A shot on the screen is heard when the barrel flashes, not when the simulation counts the shot. A soldier who dies
  before his barrel flashes is still heard, because his shot did its damage.
- The same sound plays only a few times at once and never twice in the same instant, so a big fight stays clear.
- Everything gets about 8 dB quieter while somebody talks on the radio. In the same way rifles, engines and steps dip
  for a third of a second under tank guns and explosions, so the big things sound big without being painfully loud.
- No sound repeats exactly. Each one plays a little higher or lower at random, and the versions take turns. Lower means
  bigger: the heavy tank against the medium one, a large building against a small one. A tank gun is two layers, the
  shot and the same shot far lower. After any building but a Pylon goes down, one to three more explosions follow at random
  times and pitches.
- Every vehicle keeps its own pitch and wavers a little. Tanks growl with rattling tracks on top, the heavy one lower.
  The Rover is a high, raspy engine without tracks. Engines rev up when they start and die down when they stop.
- A step is heard when the foot touches the ground, close to the screen only. Guardians stomp in armor, Cadets step
  lighter, Grunts a little heavier.
- Move orders make no sound.
- Clicks: the mechanical switch for ordinary buttons and their keys, the soft beep for screens in the game's own world
  (the briefing and the mission result). Rob picked both, and the rifle.

`SoundBank.cs` in `game/scripts/presentation/sound/` holds the volume, reach and limits of every sound. `GameSounds.cs`
plays single sounds, `SoundLoops.cs` the ones that go on, and `Main.Sound.cs` decides what is heard when.

## Files

Steam asks for AI-made audio to be declared, so every file is listed here. All of them were made with ElevenLabs
`eleven_text_to_sound_v3` on 2026-12-23 and lie in `game/assets/audio/sfx/`. The words that made each one are in
[`make_sounds.py`](../tools/audio/make_sounds.py).

| File | Heard when |
|---|---|
| `rifle.1` | a Rifleman fires. The Cadet uses it a little higher and quieter |
| `pistol.1` | the Commander fires |
| `energy_cannon.1` | a Guardian fires |
| `gun_tower.1` | a Gun Tower fires |
| `rocket_launch.1` | a Rocket Tower fires |
| `tank_gun.1` to `.3` | a tank fires |
| `shell_explosion.1` to `.3` | a tank shell or a rocket lands |
| `vehicle_explosion.1`, `.2` | a tank or Rover blows up |
| `tower_falls.1` to `.4` | a small building blows up |
| `building_falls.1` to `.3` | a large building blows up |
| `bridge_falls.1` | a bridge collapses |
| `building_placed.1` | a building is placed or a tower gets its weapon |
| `click.1`, `beep.1` | buttons |
| `footstep_light.1` to `.5` | everyone but the Guardian walks |
| `footstep_heavy.1` to `.5` | a Guardian walks |
| `tank_engine.1`, `tank_tracks.1` | a tank drives. Standing still is silent |
| `rover_engine.1` | a Rover drives |
| `fire.1` | a building or vehicle has less than 25% health |
| `welding.1` | a Grunt repairs |
| `energy_wall.1` | an energy wall is near the screen |
| `meadow.1`, `forest.1`, `lake.1` | always, mixed by what is on the screen |

## A new sound

1. Describe it in `tools/audio/make_sounds.py`. Name the thing, how it hits ("punchy", "deep") and how it ends ("short
   tail"). "For a war video game" gave the rifle its punch.
2. Put the key in the environment variable `ELEVENLABS_API_KEY`. Never write it into a file, a command or a log here.
3. `python tools/audio/make_sounds.py make tank_gun` makes three takes under `artifacts/sound/takes`. For each it prints
   how loud and how long it is, and what a listening model calls it. That model is only a filter: it also answers
   "laughs" for some good short sounds. A person has to listen before a sound counts as good.
4. `python tools/audio/make_sounds.py keep tank_gun 2 3` trims take 2, makes it as loud as the others and saves it as
   version 3. The game takes turns with all versions it finds. Sounds that are nearly all deep bass, like the tank gun,
   are quiet on small speakers. Put them in `DRIVEN` there, which adds punch in the middle.
5. Run `tools/godot.ps1 -Import` and [the checks](engineering-standards.md#sound-checks), and add the file to the table.

A second of sound costs about 11 credits. Files are plain WAV with one channel, except the background. The whole set is
about 12 MB, so keep the number of versions small.
