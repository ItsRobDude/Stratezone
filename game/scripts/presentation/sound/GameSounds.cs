using Godot;
using Stratezone.Presentation.World3D;

namespace Stratezone.Presentation.Sound;

/// <summary>
/// Everything the player hears except voices. A sound comes from its place on the map: from the left or the right, and
/// quieter the farther it is off the screen. Nothing the player has not discovered makes a sound.
/// </summary>
internal sealed partial class GameSounds : Node2D
{
    internal const string BusName = "Game";
    // Both end in the one above. While something big goes off, the small ones step back.
    private const string SmallBus = "Small";
    private const string BigBus = "Big";
    private const float PixelsPerMeter = Simulation.RtsSimulation.ContentUnitScale;
    private const int Voices = 26;
    // The oldest shot of its kind may be cut off once only its echo is left.
    private const float EchoOnly = 0.3f;
    // The middle of the screen is 6 dB quieter than the file, because each ear gets half.
    private const float CenterLoss = 6;
    private const float Inaudible = 0.02f;

    private sealed class Voice
    {
        public required AudioStreamPlayer2D Player { get; init; }
        public Sfx Sfx { get; set; }
        public float Started { get; set; }
        public float Ends { get; set; }
    }

    private readonly Voice[] _voices = new Voice[Voices];
    private readonly Dictionary<Sfx, AudioStream[]> _shots = [];
    private readonly Dictionary<Sfx, float> _lastStart = [];
    private readonly Dictionary<Sfx, int> _played = [];
    private readonly AudioStreamPlayer _interface = new() { MaxPolyphony = 4 };
    private Rect2 _view;
    private float _zoomLoss;
    private float _time;

    /// <summary>Whether the player has discovered this place on the map.</summary>
    public Func<Vector2, bool> IsKnown { private get; init; } = _ => true;
    public SoundLoops Loops { get; private set; } = null!;
    /// <summary>The map editor is a quiet place.</summary>
    public bool Muted { get; set; }

    public override void _Ready()
    {
        SetUpBus();
        foreach (var sfx in Enum.GetValues<Sfx>()) _shots[sfx] = SoundBank.Load(SoundBank.Of(sfx).File);
        for (var i = 0; i < Voices; i++) AddChild((_voices[i] = new Voice { Player = Speaker(BusName) }).Player);
        AddChild(_interface);
        AddChild(Loops = new SoundLoops(this) { Name = "Loops" });
    }

    /// <summary>Godot reports an error when the game quits in the middle of a sound, so the last ones get a moment to fade out.</summary>
    public override void _ExitTree()
    {
        Clear();
        _interface.Stop();
        if (MissionRadio.Audible) OS.DelayMsec(150);
    }

    /// <summary>It only pans. How loud a place is depends on the edge of the screen, which Godot does not look at.</summary>
    internal static AudioStreamPlayer2D Speaker(string bus = SmallBus) => new() { Bus = bus, Attenuation = 0, MaxDistance = 1e7f, AreaMask = 0, PanningStrength = 1.4f };

    /// <summary>All of it steps back while somebody talks on the radio, and a big fight never distorts.</summary>
    private static void SetUpBus()
    {
        if (AudioServer.GetBusIndex(BusName) >= 0) return;
        MissionRadio.TuneIn();
        AudioServer.AddBus();
        var bus = AudioServer.BusCount - 1;
        AudioServer.SetBusName(bus, BusName);
        // About 8 dB quieter under a voice. Godot counts everything over the threshold twice, so the ratio looks small.
        AudioServer.AddBusEffect(bus, new AudioEffectCompressor { Sidechain = MissionRadio.BusName, Threshold = -32, Ratio = 1.35f, AttackUs = 20000, ReleaseMs = 600 });
        AudioServer.AddBusEffect(bus, new AudioEffectHardLimiter { CeilingDb = -2 });
        foreach (var name in new[] { SmallBus, BigBus })
        {
            AudioServer.AddBus();
            AudioServer.SetBusName(++bus, name);
            AudioServer.SetBusSend(bus, BusName);
        }
        // About 7 dB for a third of a second. Rifles are heard again before the next shell.
        AudioServer.AddBusEffect(bus - 1, new AudioEffectCompressor { Sidechain = BigBus, Threshold = -26, Ratio = 1.3f, AttackUs = 1500, ReleaseMs = 350 });
    }

    /// <param name="view">The part of the canvas on the screen.</param>
    public void Listen(Rect2 view, float zoom, float delta)
    {
        _view = view;
        // From high up everything is a little farther away.
        _zoomLoss = Mathf.Clamp(Mathf.LinearToDb(Mathf.Min(zoom, 1.2f)) * 0.8f, -5, 1.2f);
        _time += delta;
    }

    /// <summary>From 0, too far away, to 1, on the screen.</summary>
    internal float Nearness(Vector2 canvas, float reach)
    {
        var outside = canvas.DistanceTo(canvas.Clamp(_view.Position, _view.End)) / PixelsPerMeter;
        var near = Mathf.Clamp(1 - outside / reach, 0, 1);
        return near * near;
    }

    internal float Decibels(SoundBank.Shot sound, float strength) => sound.Decibels + CenterLoss + _zoomLoss + Mathf.LinearToDb(strength);

    /// <param name="at">On the map.</param>
    /// <param name="pitch">Lower is bigger.</param>
    /// <param name="strength">1 is normal.</param>
    public void Play(Sfx sfx, Vector2 at, float pitch = 1, float strength = 1)
    {
        if (Muted || !IsKnown(at)) return;
        var sound = SoundBank.Of(sfx);
        var canvas = GroundLift.ToCanvas(at);
        strength *= Nearness(canvas, sound.Reach);
        if (strength < Inaudible || _shots[sfx] is not { Length: > 0 } versions) return;
        if (_lastStart.TryGetValue(sfx, out var last) && _time - last < sound.Gap || FreeVoice(sfx, sound) is not { } voice) return;
        _lastStart[sfx] = voice.Started = _time;
        var count = _played[sfx] = _played.GetValueOrDefault(sfx) + 1;
        voice.Sfx = sfx;
        var player = voice.Player;
        player.Stream = versions[count % versions.Length];
        player.Bus = sound.Big ? BigBus : SmallBus;
        player.PitchScale = pitch * Mathf.Lerp(1 - sound.Spread, 1 + sound.Spread, GD.Randf());
        player.VolumeDb = Decibels(sound, strength) + Mathf.Lerp(-1.5f, 0.5f, GD.Randf());
        player.Position = canvas;
        voice.Ends = _time + (float)player.Stream.GetLength() / player.PitchScale;
        if (MissionRadio.Audible) player.Play();
    }

    private Voice? FreeVoice(Sfx sfx, SoundBank.Shot sound)
    {
        var same = 0;
        Voice? free = null, oldest = null, oldestSame = null;
        foreach (var voice in _voices)
        {
            if (voice.Ends <= _time)
            {
                free ??= voice;
                continue;
            }
            if (oldest == null || voice.Started < oldest.Started) oldest = voice;
            if (voice.Sfx != sfx) continue;
            same++;
            if (oldestSame == null || voice.Started < oldestSame.Started) oldestSame = voice;
        }
        if (sound.Shy) return same < sound.AtOnce ? free : null;
        var chosen = same >= sound.AtOnce ? oldestSame : free ?? oldest;
        return chosen != null && (chosen.Ends <= _time || _time - chosen.Started > EchoOnly) ? chosen : null;
    }

    /// <summary>An ordinary button.</summary>
    public void Click() => PlayOnScreen(Sfx.Click);

    /// <summary>A screen in the game's own world, like the briefing.</summary>
    public void Beep() => PlayOnScreen(Sfx.Beep);

    private void PlayOnScreen(Sfx sfx)
    {
        if (_shots[sfx] is not { Length: > 0 } versions) return;
        _played[sfx] = _played.GetValueOrDefault(sfx) + 1;
        _interface.Stream = versions[0];
        _interface.VolumeDb = SoundBank.Of(sfx).Decibels;
        if (MissionRadio.Audible) _interface.Play();
    }

    public void Clear()
    {
        foreach (var voice in _voices)
        {
            voice.Player.Stop();
            voice.Ends = 0;
        }
        _lastStart.Clear();
        _played.Clear();
        Loops.Clear();
    }

    /// <summary>How often a sound has played since the mission started. For tools/verify_sounds.gd.</summary>
    public int Count(string sfx) => _played.GetValueOrDefault(Enum.Parse<Sfx>(sfx));

    /// <summary>How many sounds are playing right now.</summary>
    public int Playing() => _voices.Count(voice => voice.Ends > _time);
}
