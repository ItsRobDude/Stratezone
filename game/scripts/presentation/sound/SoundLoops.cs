using Godot;
using Stratezone.Presentation.World3D;

namespace Stratezone.Presentation.Sound;

/// <summary>Engines, fires and the background: sounds that go on, and swell and fade instead of starting and stopping.</summary>
internal sealed partial class SoundLoops(GameSounds sounds) : Node2D
{
    // From silent to full in about a third of a second. The background takes its time.
    private const float SwellPerSecond = 3.2f;
    private const float BackgroundPerSecond = 0.5f;

    private sealed class Loop
    {
        public required Hum Hum { get; init; }
        /// <summary>One of the two. The background comes from everywhere.</summary>
        public AudioStreamPlayer2D? Near { get; init; }
        public AudioStreamPlayer? Around { get; init; }
        public int Source { get; set; }
        public float Strength { get; set; }
        public float Wanted { get; set; }
        public float Pitch { get; set; } = 1;
        public bool Assigned { get; set; }
    }

    private readonly record struct Source(int Id, Vector2 Canvas, float Strength, float Pitch);

    // A hum has at most three speakers today. Keep its strongest sources in stable order
    // as they arrive instead of sorting a new list of every burning object each frame.
    private sealed class Group(int capacity)
    {
        public readonly List<Loop> Speakers = new(capacity);
        private readonly Source[] _nearest = new Source[capacity];
        private int _count;

        public void Offer(Source source)
        {
            int i = _count;
            while (i > 0 && source.Strength > _nearest[i - 1].Strength)
            {
                if (i < _nearest.Length) _nearest[i] = _nearest[i - 1];
                i--;
            }
            if (i == _nearest.Length) return;
            _nearest[i] = source;
            if (_count < _nearest.Length) _count++;
        }

        public void Assign()
        {
            foreach (var loop in Speakers)
            {
                loop.Wanted = 0;
                loop.Assigned = false;
            }
            // Keep playing sources on their own speakers first. New ones can only
            // take a silent speaker, including when several sources tie in strength.
            for (int pass = 0; pass < 2; pass++)
            foreach (var source in _nearest.AsSpan(0, _count))
            {
                Loop? continuing = null, silent = null;
                bool playing = false;
                foreach (var candidate in Speakers)
                {
                    if (candidate.Strength > 0 && candidate.Source == source.Id)
                    {
                        playing = true;
                        if (!candidate.Assigned) continuing ??= candidate;
                    }
                    else if (candidate.Strength <= 0 && !candidate.Assigned) silent ??= candidate;
                }
                if (playing != (pass == 0)) continue;
                var loop = continuing ?? silent;
                if (loop == null) continue;
                loop.Assigned = true;
                loop.Source = source.Id;
                loop.Wanted = source.Strength;
                loop.Pitch = source.Pitch;
                if (loop.Near != null) loop.Near.Position = source.Canvas;
            }
            Clear();
        }

        public void Clear() => _count = 0;
    }

    private readonly List<Loop> _loops = [];
    private readonly Dictionary<Hum, Group> _groups = [];

    public override void _Ready()
    {
        foreach (var hum in Enum.GetValues<Hum>())
        {
            var sound = SoundBank.Of(hum);
            if (SoundBank.LoadLoop(sound.File) is not { } stream) continue;
            var group = _groups[hum] = new Group(sound.AtOnce);
            for (var i = 0; i < sound.AtOnce; i++)
            {
                var near = hum < Hum.Meadow ? GameSounds.Speaker() : null;
                var around = near == null ? new AudioStreamPlayer { Bus = GameSounds.BusName } : null;
                if (near != null) near.Stream = stream;
                if (around != null) around.Stream = stream;
                AddChild((Node?)near ?? around);
                var loop = new Loop { Hum = hum, Near = near, Around = around };
                group.Speakers.Add(loop);
                _loops.Add(loop);
            }
        }
    }

    /// <summary>Has to be said again every frame, or it fades.</summary>
    /// <param name="source">Which vehicle or building it is, so its sound stays with it.</param>
    /// <param name="at">On the map.</param>
    /// <param name="pitch">Lower is bigger.</param>
    public void Hold(Hum hum, int source, Vector2 at, bool known, float pitch = 1)
    {
        var canvas = GroundLift.ToCanvas(at);
        var strength = known && !sounds.Muted ? sounds.Nearness(canvas, SoundBank.Of(hum).Reach) : 0;
        if (strength > 0) _groups.GetValueOrDefault(hum)?.Offer(new(source, canvas, strength, pitch));
    }

    public void Background(Hum hum, float strength) =>
        _groups.GetValueOrDefault(hum)?.Offer(new(0, Vector2.Zero, sounds.Muted ? 0 : strength, 1));

    public void Advance(float delta)
    {
        foreach (var group in _groups.Values) group.Assign();
        foreach (var loop in _loops)
        {
            var silent = loop.Strength <= 0;
            loop.Strength = Mathf.MoveToward(loop.Strength, loop.Wanted, delta * (loop.Around != null ? BackgroundPerSecond : SwellPerSecond));
            if (silent && loop.Strength <= 0) continue;
            var decibels = loop.Around != null ? SoundBank.Of(loop.Hum).Decibels + Mathf.LinearToDb(loop.Strength) : sounds.Decibels(SoundBank.Of(loop.Hum), loop.Strength);
            if (loop.Near != null)
            {
                loop.Near.VolumeDb = decibels;
                // An engine revs up as it swells and dies down as it fades.
                loop.Near.PitchScale = loop.Pitch * (loop.Hum is Hum.TankEngine or Hum.TankTracks or Hum.RoverEngine ? Mathf.Lerp(0.78f, 1, loop.Strength) : 1);
            }
            if (loop.Around != null) loop.Around.VolumeDb = decibels;
            if (loop.Strength <= 0) Stop(loop);
            else if (silent && MissionRadio.Audible)
            {
                // Two of the same must not run in step, or they sound like one loud one.
                var from = GD.Randf() * (float)(loop.Near?.Stream ?? loop.Around!.Stream).GetLength();
                loop.Near?.Play(from);
                loop.Around?.Play(from);
            }
        }
    }

    private static void Stop(Loop loop)
    {
        loop.Near?.Stop();
        loop.Around?.Stop();
        loop.Strength = 0;
    }

    public void Clear()
    {
        foreach (var group in _groups.Values) group.Clear();
        foreach (var loop in _loops) Stop(loop);
    }

    /// <summary>How strong the strongest one is, from 0 to 1. For tools/verify_sounds.gd.</summary>
    public float Strength(string hum) => _loops.Where(loop => loop.Hum == Enum.Parse<Hum>(hum)).Select(loop => loop.Strength).DefaultIfEmpty().Max();
}
