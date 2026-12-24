using Godot;

namespace Stratezone.Presentation.World3D;

/// <summary>What a tank gun throws out: the flash, the glowing shell on its way and the smoke it leaves behind it.</summary>
internal sealed partial class TankRounds : MeshInstance3D
{
    // Fast enough to belong to the bang, slow enough to see where it goes.
    private const float MetersPerSecond = 44;
    private const float FlashSeconds = 0.17f;
    private const float TrailSeconds = 0.6f;
    private static readonly Color Core = new(1.6f, 1.35f, 0.72f);
    private static readonly Color Edge = new(1.25f, 0.42f, 0.05f);

    /// <param name="Tank">Who fired it.</param>
    /// <param name="At">Where the shell strikes.</param>
    /// <param name="Center">Where the damage is.</param>
    /// <param name="Wall">It hit the side of a building.</param>
    internal readonly record struct Strike(int Tank, Vector3 At, Vector3 Center, float Radius, bool Wall);

    private sealed class Round
    {
        public required Vector3 Muzzle { get; init; }
        public required Vector3 Forward { get; init; }
        public required Strike Strike { get; init; }
        public required float Size { get; init; }
        /// <summary>False for a tank that is off the screen or hidden.</summary>
        public required bool Flash { get; init; }
        public required float Flight { get; init; }
        public float Age { get; set; }
        public bool Landed { get; set; }
    }

    private readonly List<Round> _rounds = [];
    private readonly GlowBrush _brush = new();

    public TankRounds()
    {
        Name = "TankRounds";
        Mesh = _brush.Mesh;
        CastShadow = ShadowCastingSetting.Off;
    }

    /// <param name="size">1 for the medium tank.</param>
    public void Fire(Vector3 muzzle, Vector3 forward, Strike strike, float size, bool flash, Puffs puffs)
    {
        _rounds.Add(new Round
        {
            Muzzle = muzzle, Forward = forward, Strike = strike, Size = size, Flash = flash, Flight = Mathf.Clamp(muzzle.DistanceTo(strike.At) / MetersPerSecond, 0.05f, 0.3f)
        });
        if (!flash) return;
        // Smoke from the end of the barrel, and the dust that the blast lifts off the ground.
        var side = forward.Cross(Vector3.Up);
        for (var i = 0; i < 7; i++)
            puffs.Add(PuffKind.Cloud, muzzle + forward * (0.3f + 0.35f * i) * size, forward * Mathf.Lerp(5.5f, 1.5f, i / 6f) * size + side * (GD.Randf() - 0.5f) * 1.6f + Vector3.Up * Mathf.Lerp(0.3f, 0.9f, GD.Randf()),
                Mathf.Lerp(0.45f, 0.75f, GD.Randf()) * size, Mathf.Lerp(0.9f, 1.7f, GD.Randf()), 0.8f);
        for (var i = 0; i < 10; i++)
        {
            var turn = (i + GD.Randf()) * Mathf.Tau / 10;
            var outward = new Vector3(Mathf.Cos(turn), 0, Mathf.Sin(turn));
            puffs.Add(PuffKind.Dust, muzzle with { Y = muzzle.Y - 1.45f } - forward * 1.5f + outward * 1.1f * size, outward * 2.6f * size + Vector3.Up * 0.35f,
                Mathf.Lerp(0.6f, 1, GD.Randf()) * size, Mathf.Lerp(0.8f, 1.5f, GD.Randf()));
        }
    }

    public bool IsFlying(int tank) => _rounds.Exists(round => round.Strike.Tank == tank && !round.Landed);

    /// <param name="land">Called for every shell that arrives in this frame.</param>
    public void Advance(float delta, Action<Strike> land)
    {
        if (_rounds.Count == 0) return;
        foreach (var round in _rounds)
        {
            round.Age += delta;
            if (round.Landed || round.Age < round.Flight) continue;
            round.Landed = true;
            land(round.Strike);
        }
        _rounds.RemoveAll(round => round.Age >= round.Flight + TrailSeconds);
        Visible = _rounds.Count > 0;
        if (!Visible) return;
        _brush.Begin(this);
        foreach (var round in _rounds) Draw(round);
        _brush.End();
    }

    private void Draw(Round round)
    {
        var (muzzle, target, size) = (round.Muzzle, round.Strike.At, round.Size);
        var way = Mathf.Min(1, round.Age / round.Flight);
        var head = muzzle.Lerp(target, way);
        var old = 1 - round.Age / (round.Flight + TrailSeconds);
        // The end at the gun is the older one.
        _brush.Trail(muzzle, head, (0.10f + 0.16f * (1 - old)) * size, (0.07f + 0.12f * (1 - old)) * size, new Color(0.93f, 0.89f, 0.8f, 0.34f * old * old), new Color(1, 0.9f, 0.7f, 0.62f * old));
        if (!round.Landed)
        {
            var length = Mathf.Min(2.6f, muzzle.DistanceTo(head));
            var tail = head - (target - muzzle).Normalized() * length;
            _brush.Streak(tail, head, 0.17f * size, new Color(Edge, 0.75f));
            _brush.Streak(tail.Lerp(head, 0.3f), head, 0.075f * size, Core);
            _brush.Flare(head, 0.42f * size, new Color(Edge, 0.7f));
            _brush.Flare(head, 0.17f * size, Core);
        }
        if (!round.Flash || round.Age >= FlashSeconds) return;
        var heat = 1 - round.Age / FlashSeconds;
        var forward = round.Forward;
        var side = forward.Cross(Vector3.Up);
        var ball = muzzle + forward * 0.45f * size;
        _brush.Pool(muzzle with { Y = muzzle.Y - 1.5f }, 4.2f * size, new Color(1.3f, 0.7f, 0.25f, 0.55f * heat));
        _brush.Flare(ball + forward * 0.5f * size, 2.4f * size * Mathf.Sqrt(heat), new Color(Edge, 0.75f));
        _brush.Flame(muzzle, muzzle + forward * 4.2f * size * (0.55f + 0.45f * heat), 1.15f * size * heat, Core, Edge);
        // The muzzle brake lets some of it out on both sides.
        for (var sign = -1; sign <= 1; sign += 2)
            _brush.Flame(muzzle - forward * 0.1f, muzzle + (side * sign * 2.3f - forward * 0.4f) * size * heat, 0.5f * size * heat, Core, Edge);
        _brush.Flare(ball, 1.15f * size * heat, Core);
    }

    public void Clear()
    {
        _rounds.Clear();
        Hide();
    }
}
