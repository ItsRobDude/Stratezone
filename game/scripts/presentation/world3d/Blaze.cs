using Godot;

namespace Stratezone.Presentation.World3D;

/// <summary>What one damaged building or vehicle shows: scorch marks, then smoke as well, then fire as well.</summary>
/// <param name="spots">Where it burns, in the model's own space. The first one smokes first.</param>
/// <param name="size">Compared with an ordinary building.</param>
internal sealed class Blaze(Vector3[] spots, float size)
{
    public const int Scorched = 1;
    public const int Smoking = 2;
    public const int Burning = 3;
    private const float SmokeEvery = 0.27f;
    private const float SmokeLife = 3.4f;
    private const float FireEvery = 0.075f;
    private const float FireLife = 0.6f;
    private float _smokeOwed;
    private float _fireOwed;
    private int _turn;

    /// <summary>From 0 to 1. It follows the stage within a second, or repairs would wipe the marks off in one frame.</summary>
    public float Soot { get; private set; }

    /// <summary>The first numbers from "Damage and destruction" in docs/3d-presentation-plan.md.</summary>
    public static int Stage(float health, float full) => (health / Mathf.Max(full, 1)) switch
    {
        >= 0.75f => 0,
        >= 0.5f => Scorched,
        >= 0.25f => Smoking,
        _ => Burning
    };

    /// <param name="appeared">It just came on camera, so its smoke has been rising for a while.</param>
    /// <returns>Whether the scorch marks changed.</returns>
    public bool Advance(Puffs puffs, Transform3D model, int stage, float delta, bool appeared)
    {
        var before = Soot;
        var soot = stage / (float)Burning;
        Soot = appeared ? soot : Mathf.MoveToward(Soot, soot, delta * 0.9f);
        if (stage == 0) return Soot != before;
        if (appeared) (_smokeOwed, _fireOwed) = (SmokeLife, FireLife);
        var burning = stage >= Burning ? spots.Length : 0;
        Let(puffs, PuffKind.Smoke, model, Mathf.Max(burning, stage >= Smoking ? 1 : 0), SmokeEvery, SmokeLife, ref _smokeOwed, delta);
        Let(puffs, PuffKind.Fire, model, burning, FireEvery, FireLife, ref _fireOwed, delta);
        return Soot != before;
    }

    private void Let(Puffs puffs, PuffKind kind, Transform3D model, int from, float every, float life, ref float owed, float delta)
    {
        if (from == 0)
        {
            owed = 0;
            return;
        }
        every /= from;
        for (owed += delta; owed >= every;)
        {
            owed -= every;
            var spread = new Vector3(GD.Randf() - 0.5f, 0, GD.Randf() - 0.5f);
            var fire = kind == PuffKind.Fire;
            puffs.Add(kind, model * spots[_turn++ % from] + spread * size * (fire ? 0.7f : 0.4f),
                spread * 0.5f + Vector3.Up * (fire ? 2.1f : 1.75f) * Mathf.Lerp(0.8f, 1.2f, GD.Randf()),
                size * (fire ? 0.62f : 0.8f) * Mathf.Lerp(0.75f, 1.2f, GD.Randf()), life * Mathf.Lerp(0.8f, 1, GD.Randf()), age: owed);
        }
    }
}
