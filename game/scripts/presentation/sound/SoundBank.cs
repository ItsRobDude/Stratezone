using Godot;

namespace Stratezone.Presentation.Sound;

/// <summary>Sounds that play once.</summary>
internal enum Sfx
{
    Rifle, Pistol, EnergyCannon, GunTower, RocketLaunch, TankGun, TankBoom, ShellExplosion, VehicleExplosion,
    TowerFalls, BuildingFalls, BridgeFalls, BuildingPlaced, FootstepLight, FootstepHeavy, Click, Beep
}

/// <summary>Sounds that go on until their source stops. The last three are the background.</summary>
internal enum Hum { TankEngine, TankTracks, RoverEngine, Fire, Welding, EnergyWall, Meadow, Forest, Lake }

/// <summary>
/// How loud every sound is and how often it may play at once. The files are all equally loud, so this is the place to
/// change the balance. They come from tools/audio/make_sounds.py, see docs/sound-effects.md.
/// </summary>
internal static class SoundBank
{
    /// <param name="File">Under assets/audio/sfx, without the number of the version.</param>
    /// <param name="Decibels">Next to the others.</param>
    /// <param name="Reach">How many meters outside the screen it can still be heard.</param>
    /// <param name="AtOnce">More than this many of the same sound only make noise.</param>
    /// <param name="Gap">Seconds before the same sound may start again.</param>
    internal readonly record struct Shot(string File, float Decibels, float Reach, int AtOnce, float Gap)
    {
        /// <summary>How much higher or lower it may randomly play, so the same file never sounds the same twice.</summary>
        public float Spread { get; init; } = 0.05f;
        /// <summary>Everything small makes room for it for a moment.</summary>
        public bool Big { get; init; }
        /// <summary>Never cuts another sound off to be heard.</summary>
        public bool Shy { get; init; }
    }

    internal static Shot Of(Sfx sfx) => sfx switch
    {
        Sfx.Rifle => new("rifle", -10, 14, 6, 0.05f),
        Sfx.Pistol => new("pistol", -10, 14, 2, 0.06f),
        Sfx.EnergyCannon => new("energy_cannon", -8, 18, 4, 0.07f),
        Sfx.GunTower => new("gun_tower", -14, 18, 3, 0.09f),
        Sfx.RocketLaunch => new("rocket_launch", -6, 22, 3, 0.09f),
        Sfx.TankGun => new("tank_gun", 0, 30, 4, 0.08f) { Big = true, Spread = 0.07f },
        // The same shot far lower, for the punch in the stomach.
        Sfx.TankBoom => new("tank_gun", -4, 30, 3, 0.1f) { Big = true },
        Sfx.ShellExplosion => new("shell_explosion", -2, 30, 4, 0.08f) { Big = true, Spread = 0.13f },
        Sfx.VehicleExplosion => new("vehicle_explosion", -1, 34, 3, 0.12f) { Big = true, Spread = 0.1f },
        Sfx.TowerFalls => new("tower_falls", -3, 30, 3, 0.12f) { Big = true, Spread = 0.14f },
        Sfx.BuildingFalls => new("building_falls", 0, 40, 2, 0.2f) { Big = true, Spread = 0.12f },
        Sfx.BridgeFalls => new("bridge_falls", 0, 40, 2, 0.2f) { Big = true, Spread = 0.08f },
        Sfx.BuildingPlaced => new("building_placed", -8, 14, 2, 0.1f),
        Sfx.FootstepLight => new("footstep_light", -13, 3, 4, 0.05f) { Spread = 0.12f, Shy = true },
        Sfx.FootstepHeavy => new("footstep_heavy", -17, 5, 3, 0.06f) { Spread = 0.1f, Shy = true },
        Sfx.Click => new("click", -14, 0, 2, 0.03f),
        Sfx.Beep => new("beep", -18, 0, 2, 0.03f),
        _ => throw new ArgumentOutOfRangeException(nameof(sfx), sfx, null)
    };

    internal static Shot Of(Hum hum) => hum switch
    {
        Hum.TankEngine => new("tank_engine", -13, 16, 3, 0),
        Hum.TankTracks => new("tank_tracks", -19, 12, 2, 0),
        Hum.RoverEngine => new("rover_engine", -18, 12, 3, 0),
        Hum.Fire => new("fire", -9, 12, 3, 0),
        Hum.Welding => new("welding", -16, 10, 2, 0),
        Hum.EnergyWall => new("energy_wall", -16, 5, 2, 0),
        Hum.Meadow => new("meadow", -15, 0, 1, 0),
        Hum.Forest => new("forest", -14, 0, 1, 0),
        Hum.Lake => new("lake", -13, 0, 1, 0),
        _ => throw new ArgumentOutOfRangeException(nameof(hum), hum, null)
    };

    /// <summary>All versions of a sound, so the same one does not repeat. Empty when the files are missing.</summary>
    internal static AudioStream[] Load(string file)
    {
        var versions = new List<AudioStream>();
        string path;
        while (ResourceLoader.Exists(path = $"res://assets/audio/sfx/{file}.{versions.Count + 1}.wav")) versions.Add(GD.Load<AudioStream>(path));
        return [.. versions];
    }

    internal static AudioStream? LoadLoop(string file)
    {
        if (Load(file) is not [AudioStreamWav loop, ..]) return null;
        loop.LoopMode = AudioStreamWav.LoopModeEnum.Forward;
        loop.LoopEnd = Mathf.RoundToInt(loop.GetLength() * loop.MixRate);
        return loop;
    }
}
