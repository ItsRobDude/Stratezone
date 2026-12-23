using Godot;

namespace Stratezone.Presentation.World3D;

/// <summary>
/// Stains left where soldiers die. They stay for the rest of the mission after the body is gone.
/// One draw call however many there are. Past the limit the oldest is replaced.
/// </summary>
internal sealed partial class BloodStains : MultiMeshInstance3D
{
    internal const int Limit = 256;
    private const float QuadMeters = 3f;
    private const float DrySeconds = 25f; // Matches blood.gdshader.
    private readonly List<(int Index, float Seed, float Age)> _wet = [];
    private int _next;

    public BloodStains()
    {
        Name = "BloodStains";
        CastShadow = ShadowCastingSetting.Off;
        MaterialOverride = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://scripts/presentation/world3d/blood.gdshader"),
            // Drawn before the shadow pass, so a soldier walking past still shades the stain.
            RenderPriority = -1
        };
        Multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true,
            Mesh = new PlaneMesh { Size = Vector2.One * QuadMeters }, InstanceCount = Limit, VisibleInstanceCount = 0
        };
        // Stains cover the whole map, so skip rebuilding the bounds on every death.
        CustomAabb = new Aabb(new Vector3(-400, -10, -400), new Vector3(800, 30, 800));
    }

    /// <param name="away">Ground direction the shot was travelling. Drops land on that side.</param>
    /// <param name="fresh">False for a death off camera, which shows as already dry.</param>
    public void Spill(Vector3 point, Vector3 away, bool fresh)
    {
        var index = _next;
        _next = (_next + 1) % Limit;
        _wet.RemoveAll(stain => stain.Index == index);
        var seed = GD.Randf();
        away.Y = 0;
        var yaw = away.LengthSquared() > 0.0001f ? Mathf.Atan2(away.X, away.Z) : seed * Mathf.Tau;
        Multimesh.SetInstanceTransform(index, new Transform3D(new Basis(Vector3.Up, yaw), point + Vector3.Up * 0.006f));
        SetAge(index, seed, fresh ? 0 : DrySeconds);
        if (fresh) _wet.Add((index, seed, 0));
        Multimesh.VisibleInstanceCount = Mathf.Max(Multimesh.VisibleInstanceCount, index + 1);
    }

    /// <summary>Takes away the stains in some places.</summary>
    public void Remove(Func<Vector3, bool> where)
    {
        for (var i = 0; i < Multimesh.VisibleInstanceCount; i++)
            if (where(Multimesh.GetInstanceTransform(i).Origin))
                Multimesh.SetInstanceTransform(i, new Transform3D(Basis.FromScale(Vector3.Zero), Vector3.Down * 5));
    }

    public void Advance(float delta)
    {
        for (var i = _wet.Count - 1; i >= 0; i--)
        {
            var (index, seed, age) = _wet[i];
            age = Mathf.Min(age + delta, DrySeconds);
            SetAge(index, seed, age);
            if (age < DrySeconds) _wet[i] = (index, seed, age);
            else _wet.RemoveAt(i);
        }
    }

    public void Clear()
    {
        Multimesh.VisibleInstanceCount = 0;
        _wet.Clear();
        _next = 0;
    }

    private void SetAge(int index, float seed, float age) =>
        Multimesh.SetInstanceCustomData(index, new Color(seed, age, 0, 0));
}
