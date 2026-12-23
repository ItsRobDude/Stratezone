using Godot;
using Stratezone.Simulation;

namespace Stratezone.Presentation.World3D;

/// <summary>
/// What a destroyed building or vehicle leaves behind, on a burnt patch of ground. It burns out and lies there until it is
/// told to fade. Only a picture: the simulation knows nothing about it, so it stops nobody and hides from no shot.
/// </summary>
internal sealed class Wreckage
{
    private const float FireSeconds = 5f;
    private const float SmokeSeconds = 14f;
    private const float FadeSeconds = 1.6f;
    // From the middle of a Rover or a tank to its nose.
    private const float NoseMeters = 2.5f;
    private readonly Node3D? _model;
    private readonly MeshInstance3D _mark;
    private readonly GeometryInstance3D[] _fading;
    private readonly Blaze _blaze;
    private readonly Transform3D _toLocal;
    private float _age;
    private float _faded;

    public Vector3 Position { get; }
    public bool Fading { get; private set; }

    /// <summary>The outline of the building it was. Null for a vehicle.</summary>
    public BuildingFootprint? Footprint { get; init; }

    /// <summary>Half as wide as the vehicle it was, in meters.</summary>
    public float Girth { get; init; }

    /// <param name="model">Already in the scene, or null when there is nothing to show but the ground.</param>
    /// <param name="mark">Half the size of the burnt patch, in meters.</param>
    public Wreckage(Node parent, Node3D? model, Vector3 at, float yaw, Vector2 mark, Blaze blaze)
    {
        _model = model;
        _blaze = blaze;
        _mark = new MeshInstance3D
        {
            Name = "BurnMark", Position = Position = at + Vector3.Up * 0.003f, Rotation = Vector3.Up * yaw, Scale = new Vector3(mark.X, 1, mark.Y),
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
        _toLocal = new Transform3D(new Basis(Vector3.Up, yaw), Position).AffineInverse();
    }

    /// <summary>Whether this is a vehicle, and something of this size stands in it.</summary>
    /// <param name="girth">Half as wide as whoever stands there. Nothing for a soldier.</param>
    public bool Holds(Vector3 at, float girth)
    {
        if (Footprint != null) return false;
        var inside = _toLocal * at;
        return Mathf.Abs(inside.X) < Girth + girth * 0.6f && Mathf.Abs(inside.Z) < NoseMeters + girth * 0.6f;
    }

    public void Fade() => Fading = true;

    /// <summary>Returns false once it is gone.</summary>
    public bool Advance(Puffs puffs, float delta)
    {
        if (!Fading)
        {
            if (_age < SmokeSeconds)
                _blaze.Advance(puffs, new Transform3D(_mark.Basis.Orthonormalized(), Position), _age < FireSeconds ? Blaze.Burning : Blaze.Smoking, delta, false);
            _age += delta;
            return true;
        }
        _faded += delta / FadeSeconds;
        if (_faded >= 1)
        {
            Release();
            return false;
        }
        foreach (var part in _fading) part.Transparency = _faded;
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
