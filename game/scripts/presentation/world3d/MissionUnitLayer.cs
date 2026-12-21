using Godot;
using Stratezone.Simulation;
using Units = Stratezone.Simulation.ContentIds.Units;

namespace Stratezone.Presentation.World3D;

/// <summary>One transparent, depth-tested 3D pass between the map and its order/selection overlays.</summary>
public partial class MissionUnitLayer : Sprite2D
{
    private const float PixelsPerMeter = RtsSimulation.ContentUnitScale;
    private const float Tilt = Mathf.Pi / 4f;
    private readonly Dictionary<int, MissionUnitModel> _models = [];
    private readonly Dictionary<string, PackedScene?> _scenes = [];
    private readonly SubViewport _viewport = new()
    {
        Name = "UnitViewport", OwnWorld3D = true, TransparentBg = true,
        Msaa3D = Viewport.Msaa.Msaa4X, HandleInputLocally = false,
        RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible
    };
    private readonly Camera3D _camera = new()
    {
        Projection = Camera3D.ProjectionType.Orthogonal, Near = 1, Far = 300,
        Rotation = new(-Tilt, 0, 0), Environment = new Godot.Environment
        {
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new("e3edff"), AmbientLightEnergy = 0.62f
        }
    };

    public override void _Ready()
    {
        ZIndex = 1;
        AddChild(_viewport);
        Texture = _viewport.GetTexture();
        _viewport.AddChild(_camera);
        var sun = new DirectionalLight3D
        {
            LightColor = new("fff1db"), LightEnergy = 1.55f, ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
            DirectionalShadowMaxDistance = 230, ShadowBias = 0.025f, ShadowNormalBias = 0.6f
        };
        _viewport.AddChild(sun);
        sun.LookAt(new Vector3(0.55f, -1, -0.65f));
        var fill = new DirectionalLight3D { LightColor = new("bedbff"), LightEnergy = 0.84f };
        _viewport.AddChild(fill);
        fill.LookAt(new Vector3(-0.66f, -0.44f, 0.4f));
        _viewport.AddChild(new MeshInstance3D
        {
            Name = "Shadows", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new PlaneMesh { Size = new(800, 800) },
            MaterialOverride = new ShaderMaterial
            {
                Shader = GD.Load<Shader>("res://scripts/presentation/world3d/unit_shadows.gdshader")
            }
        });
    }

    // Project the entire game board once, so ground distances, unit positions and
    // building foundations agree at 45 degrees. Editor coordinates stay top-down.
    public static readonly Vector2 MapScale = new(1, Mathf.Sin(Tilt));
    public static readonly Vector2 BillboardScale = Vector2.One / MapScale;

    public static Vector3 Ground(Vector2 point) =>
        new(point.X / PixelsPerMeter, 0, point.Y / PixelsPerMeter);

    public void Align(Camera2D camera)
    {
        var size = (Vector2I)GetViewportRect().Size;
        if (size.X < 2 || size.Y < 2) return;
        if (_viewport.Size != size) _viewport.Size = size;
        GlobalPosition = camera.GlobalPosition;
        Scale = Vector2.One / camera.Zoom;
        _camera.Size = size.Y * Scale.X / PixelsPerMeter;
        _camera.Position = Ground(GlobalPosition) + new Vector3(0, 100, 100);
    }

    public bool Supports(string unitId) => SceneFor(unitId) != null;

    private InfantryCombatMotion? Shooter(int? sourceId) =>
        sourceId is { } id && _models.TryGetValue(id, out var shooter) ? shooter.VisibleShooter : null;

    internal MissionUnitModel? ShotTarget(int? id) =>
        id is { } key && _models.TryGetValue(key, out var model) && model.VisiblePosition != null ? model : null;

    // Clip only the visual tracer against rendered surfaces. Combat already resolved the shot.
    internal static Vector3 SurfaceImpact(GeometryInstance3D[] surfaces, Vector3 muzzle, Vector3 end)
    {
        foreach (var surface in surfaces)
        {
            if (surface is not MeshInstance3D mesh) continue;
            var transform = mesh.GlobalTransform;
            var local = transform.AffineInverse();
            var triangles = mesh.Mesh.GenerateTriangleMesh();
            if (triangles == null) continue;
            using var hit = triangles.IntersectSegment(local * muzzle, local * end);
            if (hit.TryGetValue("position", out var point)) end = transform * point.AsVector3();
        }
        return end;
    }

    public void Present(GreyboxSimUnit view, float delta)
    {
        var state = view.State;
        view.HasIncomingTracer = state.HitFlashSeconds > 0 && Shooter(state.LastIncomingAttackerId) != null;
        _models.TryGetValue(state.EntityId, out var model);
        if (!view.Visible || !view.ModelActive)
        {
            model?.Hide();
            return;
        }
        if (model == null)
        {
            var root = SceneFor(state.Definition.Id)!.Instantiate<Node3D>();
            root.Name = $"Model_{state.EntityId}_{state.Definition.Id}";
            _viewport.AddChild(root);
            model = new MissionUnitModel(root, state);
            _models.Add(state.EntityId, model);
        }
        view.HasOutgoingTracer = model.HasWeaponClips;
        model.Present(view, delta, this);
    }

    public void Forget(int id)
    {
        if (_models.Remove(id, out var model)) model.Release();
    }

    public void Clear()
    {
        foreach (var model in _models.Values) model.Release();
        _models.Clear();
        ClearBuildings();
    }

    private PackedScene? SceneFor(string unitId)
    {
        if (_scenes.TryGetValue(unitId, out var cached)) return cached;
        if (!unitId.StartsWith("unit_", StringComparison.Ordinal)) return null;
        var wrapper = unitId switch
        {
            Units.Rover => "RoverRts",
            Units.MediumTank => "MediumTankRts",
            Units.Tank => "HeavyTankRts",
            _ => null
        };
        var family = wrapper == null ? "infantry_rts" : "vehicles_rts";
        var slug = unitId.Substring("unit_".Length);
        var glb = $"res://assets/models/studies/{family}/{slug}_rts.glb";
        var path = wrapper == null ? glb : $"res://scenes/studies/{wrapper}.tscn";
        return _scenes[unitId] = LoadModel(glb, path);
    }

    internal static PackedScene? LoadModel(string glb, string path)
    {
        // An LFS pointer is a text file, even when a stale editor import of it still exists.
        // Exported games use remapped resources and need no loose GLB.
        if (Godot.FileAccess.FileExists(glb))
        {
            using var file = Godot.FileAccess.Open(glb, Godot.FileAccess.ModeFlags.Read);
            if (file == null || file.Get32() != 0x46546C67) return null;
        }
        return ResourceLoader.Exists(glb) ? GD.Load<PackedScene>(path) : null;
    }
}
