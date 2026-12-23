using Godot;
using Stratezone.Simulation;

namespace Stratezone.Presentation.World3D;

/// <summary>
/// What a destroyed building or vehicle leaves behind, on a burnt patch of ground. It burns out, lies there for a while
/// and fades. Only a picture: the simulation knows nothing about it, so it stops nobody and hides from no shot.
/// </summary>
internal sealed class Wreckage
{
    private const float FireSeconds = 5f;
    private const float SmokeSeconds = 14f;
    private const float FadeSeconds = 1.6f;
    private readonly Node3D? _model;
    private readonly MeshInstance3D _mark;
    private readonly GeometryInstance3D[] _fading;
    private readonly Blaze _blaze;
    private readonly float _rest;
    private float _age;

    public Vector3 Position => _mark.Position;

    /// <summary>The outline of the building it was. Null for a vehicle.</summary>
    public BuildingFootprint? Footprint { get; init; }

    /// <param name="model">Already in the scene, or null when there is nothing to show but the ground.</param>
    /// <param name="mark">Half the size of the burnt patch, in meters.</param>
    public Wreckage(Node parent, Node3D? model, Vector3 at, float yaw, Vector2 mark, Blaze blaze, float rest)
    {
        _model = model;
        _blaze = blaze;
        _rest = rest;
        _mark = new MeshInstance3D
        {
            Name = "BurnMark", Position = at + Vector3.Up * 0.003f, Rotation = Vector3.Up * yaw, Scale = new Vector3(mark.X, 1, mark.Y),
            Mesh = new PlaneMesh { Size = Vector2.One * 2 }, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            // Under blood and shadows.
            MaterialOverride = new ShaderMaterial
            {
                Shader = GD.Load<Shader>("res://scripts/presentation/world3d/burn_mark.gdshader"), RenderPriority = -2
            }
        };
        _mark.SetInstanceShaderParameter("seed", GD.Randf() * 40);
        parent.AddChild(_mark);
        var parts = model?.FindChildren("*", "GeometryInstance3D", true, false).OfType<GeometryInstance3D>() ?? [];
        if (model is GeometryInstance3D self) parts = parts.Append(self);
        _fading = [.. parts, _mark];
    }

    /// <summary>Returns false once it is gone.</summary>
    /// <param name="occupied">Somebody stands in it, so it goes now.</param>
    public bool Advance(Puffs puffs, float delta, bool occupied)
    {
        if (occupied) _age = Mathf.Max(_age, _rest);
        var stage = _age < FireSeconds ? Blaze.Burning : _age < SmokeSeconds ? Blaze.Smoking : 0;
        if (_age < _rest) _blaze.Advance(puffs, new Transform3D(_mark.Basis.Orthonormalized(), _mark.Position), stage, delta, false);
        _age += delta;
        var fade = (_age - _rest) / FadeSeconds;
        if (fade >= 1)
        {
            Release();
            return false;
        }
        if (fade > 0) foreach (var part in _fading) part.Transparency = fade;
        return true;
    }

    public void Release()
    {
        foreach (var node in new[] { _model, _mark })
        {
            node?.GetParent().RemoveChild(node);
            node?.QueueFree();
        }
    }
}
