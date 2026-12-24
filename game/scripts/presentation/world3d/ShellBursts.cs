using Godot;

namespace Stratezone.Presentation.World3D;

/// <summary>
/// Explosions where splash shells land, drawn at the size of the damage. Two draw calls however
/// many there are. Past the limit the oldest is replaced.
/// </summary>
internal sealed partial class ShellBursts : Node3D
{
    internal const int Limit = 48;
    private const float ScorchSeconds = 9f; // Matches shell_burst.gdshader.
    private readonly List<(int Index, Color Data)> _live = [];
    private readonly MultiMesh _ground;
    private readonly MultiMesh _fire;
    private int _next;

    public ShellBursts()
    {
        Name = "ShellBursts";
        // Scorches go under blood and shadows. Fire goes over both.
        _ground = Pass("Ground", true, -2);
        _fire = Pass("Fire", false, 1);
    }

    /// <param name="radius">Blast radius in metres.</param>
    /// <param name="ground">False for a hit on a wall, which leaves no ring or scorch.</param>
    /// <param name="fire">How much bigger the fireball is. The ring on the ground always shows the damage.</param>
    public void Burst(Vector3 point, float radius, bool ground, float fire = 1)
    {
        var index = _next;
        _next = (_next + 1) % Limit;
        _live.RemoveAll(burst => burst.Index == index);
        var data = new Color(GD.Randf(), 0, radius, ground ? 1 : 0);
        _ground.SetInstanceTransform(index, new Transform3D(Basis.Identity, point with { Y = GroundLift.HeightAt(new Vector2(point.X, point.Z) * Simulation.RtsSimulation.ContentUnitScale) + 0.004f }));
        _fire.SetInstanceTransform(index, new Transform3D(Basis.Identity.Scaled(Vector3.One * fire), point));
        Apply(index, data);
        _live.Add((index, data));
        _ground.VisibleInstanceCount = _fire.VisibleInstanceCount = Mathf.Max(_fire.VisibleInstanceCount, index + 1);
    }

    /// <summary>Takes away the scorches in some places.</summary>
    public void RemoveScorches(Func<Vector3, bool> where)
    {
        for (var i = 0; i < _live.Count; i++)
        {
            var (index, data) = _live[i];
            if (!where(_ground.GetInstanceTransform(index).Origin)) continue;
            data.A = 0;
            Apply(index, data);
            _live[i] = (index, data);
        }
    }

    public void Advance(float delta)
    {
        for (var i = _live.Count - 1; i >= 0; i--)
        {
            var (index, data) = _live[i];
            data.G = Mathf.Min(data.G + delta, ScorchSeconds);
            Apply(index, data);
            if (data.G < ScorchSeconds) _live[i] = (index, data);
            else _live.RemoveAt(i);
        }
    }

    public void Clear()
    {
        _ground.VisibleInstanceCount = _fire.VisibleInstanceCount = 0;
        _live.Clear();
        _next = 0;
    }

    private void Apply(int index, Color data)
    {
        _ground.SetInstanceCustomData(index, data);
        _fire.SetInstanceCustomData(index, data);
    }

    private MultiMesh Pass(string name, bool ground, int priority)
    {
        var material = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://scripts/presentation/world3d/shell_burst.gdshader"), RenderPriority = priority
        };
        material.SetShaderParameter("ground", ground);
        var mesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true,
            Mesh = new QuadMesh { Size = Vector2.One * 2 }, InstanceCount = Limit, VisibleInstanceCount = 0
        };
        AddChild(new MultiMeshInstance3D
        {
            Name = name, Multimesh = mesh, MaterialOverride = material,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            // Bursts cover the whole map, so skip rebuilding the bounds on every shell.
            CustomAabb = new Aabb(new Vector3(-400, -10, -400), new Vector3(800, 30, 800))
        });
        return mesh;
    }
}
