using Godot;
using Stratezone.Presentation.Sound;
using Stratezone.Presentation.Studies;
using Stratezone.Simulation;
using Units = Stratezone.Simulation.ContentIds.Units;

namespace Stratezone.Presentation.World3D;

/// <summary>One transparent, depth-tested 3D pass between the map and its order/selection overlays.</summary>
public partial class MissionUnitLayer : Sprite2D
{
    private const float PixelsPerMeter = RtsSimulation.ContentUnitScale;
    private const float Tilt = Mathf.Pi / 4f;
    private const float FarZoomThreshold = 0.75f;
    private readonly Dictionary<int, MissionUnitModel> _models = [];
    private readonly List<FallenSoldier> _fallen = [];
    /// <summary>Whether a place on the map is the hole of a collapsed bridge. Nothing can lie there.</summary>
    public Func<Vector2, bool> IsOverGap { private get; set; } = _ => false;
    /// <summary>Whether the player has discovered a place on the map.</summary>
    public Func<Vector2, bool> IsKnown { private get; set; } = _ => true;
    internal GameSounds? Sounds { get; init; }
    /// <summary>A barrel flashed, a soldier's or a tank's.</summary>
    internal Action<UnitState>? Fired { get; init; }
    private BloodStains _blood = null!;
    private MeshInstance3D _shadows = null!;
    private HeightField? _ground;
    // Ids are never used twice, so a dead tank stays in here and its last shell still explains the hit on its target.
    private readonly Dictionary<int, float> _shellFlashes = [];
    private readonly List<Shell> _shells = [];
    private readonly TankRounds _rounds = new();
    private readonly List<BridgeState> _fallingBridges = [];
    private ShellBursts _bursts = null!;
    private readonly Dictionary<string, PackedScene?> _scenes = [];
    private readonly HashSet<Mesh> _vehicleMeshes = [];
    private readonly Queue<Mesh> _pendingImpactMeshes = [];
    private readonly SubViewport _viewport = new()
    {
        Name = "UnitViewport", OwnWorld3D = true, TransparentBg = true,
        Msaa3D = Viewport.Msaa.Msaa4X, HandleInputLocally = false,
        RenderTargetUpdateMode = SubViewport.UpdateMode.WhenVisible
    };
    private readonly Camera3D _camera = new()
    {
        Projection = Camera3D.ProjectionType.Orthogonal, Near = 1, Far = 300,
        Rotation = new(-Tilt, 0, 0)
    };
    private MissionDaylight _daylight = null!;
    private RayPipelines? _rayPipelines;
    internal RayPipelines RayPipelines => _rayPipelines ??= new();
    internal int RayPipelineBuilds => _rayPipelines?.Builds ?? 0;

    public override void _ExitTree()
    {
        _rayPipelines?.Release();
        _rayPipelines = null;
    }

    internal void SetRayLighting(Compositor? compositor) => _camera.Compositor = compositor;

    internal void CollectRayModels(ActorRayScene scene)
    {
        foreach (var building in _structures.Values)
            if (building.Root.Visible && !building.Falling)
                foreach (var part in building.Meshes)
                    scene.Rigid(part, building.Applied?.Enemy == true, vehicle: false);
        foreach (var model in _models.Values) model.CollectRayModel(scene);
    }

    internal void UseDaylight(MissionDaylight.Profile profile, bool high)
    {
        _daylight.Apply(profile, high);
        _viewport.MeshLodThreshold = high ? 0.25f : 1;
        var material = (ShaderMaterial)_shadows.MaterialOverride;
        material.Shader = GD.Load<Shader>(high ? "res://scripts/presentation/world3d/unit_contact.gdshader"
            : "res://scripts/presentation/world3d/unit_shadows.gdshader");
    }

    public override void _Ready()
    {
        ZIndex = 1;
        AddChild(_viewport);
        Texture = _viewport.GetTexture();
        _viewport.AddChild(_camera);
        _daylight = new MissionDaylight(_viewport, _camera, terrain: false);
        _viewport.AddChild(_shadows = new MeshInstance3D
        {
            Name = "Shadows", CastShadow = GeometryInstance3D.ShadowCastingSetting.Off,
            Mesh = new PlaneMesh { Size = new(800, 800) },
            MaterialOverride = new ShaderMaterial()
        });
        UseDaylight(MissionDaylight.Meadow, high: false);
        _viewport.AddChild(_blood = new BloodStains());
        _viewport.AddChild(_bursts = new ShellBursts());
        _viewport.AddChild(_rounds);
        ReadyDamage();
    }

    /// <summary>Shadows fall on the ground of this mission.</summary>
    public void UseGround(HeightField? ground)
    {
        if (ReferenceEquals(ground, _ground)) return;
        _ground = ground;
        _shadows.Mesh = ground is null ? new PlaneMesh { Size = new(800, 800) } : LandMesh.Plain(ground);
    }

    // Project the entire game board once, so ground distances, unit positions and
    // building foundations agree at 45 degrees. Editor coordinates stay top-down.
    public static readonly Vector2 MapScale = new(1, Mathf.Sin(Tilt));
    public static readonly Vector2 BillboardScale = Vector2.One / MapScale;

    /// <summary>
    /// How much bigger everything is drawn than on a 1280x720 screen. A bigger screen shows the same piece of ground,
    /// not more of it, or troops would shrink to specks on a 4K television.
    /// </summary>
    public static float ScreenFactor(Vector2 screen) => Mathf.Max(0.5f, Mathf.Min(screen.X / 1280, screen.Y / 720));

    /// <summary>A place on the map, at the height of its ground.</summary>
    public static Vector3 Ground(Vector2 point) => Flat(point) + Vector3.Up * GroundLift.HeightAt(point);

    /// <summary>For directions, and for the camera, which hangs over the canvas and not over the ground.</summary>
    public static Vector3 Flat(Vector2 point) => new(point.X / PixelsPerMeter, 0, point.Y / PixelsPerMeter);

    /// <summary>Zoomed out so far that a soldier is about 20 pixels tall.</summary>
    internal bool IsFarZoom { get; private set; }
    private int _visibleInfantry;
    internal bool StaggerCrowdPoses { get; private set; }

    public void Align(Camera2D camera)
    {
        IsFarZoom = camera.Zoom.X < FarZoomThreshold;
        // Use the last presented count so all soldiers in this frame get the same policy.
        StaggerCrowdPoses = _visibleInfantry >= 80 && !IsFarZoom && camera.Zoom.X <= 1.15f;
        _visibleInfantry = 0;
        var size = (Vector2I)GetViewportRect().Size;
        if (size.X < 2 || size.Y < 2) return;
        if (_viewport.Size != size) _viewport.Size = size;
        GlobalPosition = camera.GlobalPosition;
        Scale = Vector2.One / camera.Zoom;
        _daylight.Align(GlobalPosition, size.Y * Scale.X / PixelsPerMeter);
    }

    public bool Supports(string unitId) => SceneFor(unitId) != null;

    private InfantryCombatMotion? Shooter(int? sourceId) =>
        sourceId is { } id && _models.TryGetValue(id, out var shooter) ? shooter.VisibleShooter : null;

    /// <summary>His model fires on screen, and is heard when it does.</summary>
    internal bool ShowsShotsOf(int unitId) => Shooter(unitId) != null || VisibleTank(unitId) != null;

    private MissionUnitModel? VisibleTank(int unitId) => ShotTarget(unitId) is { IsVehicle: true } tank ? tank : null;

    internal void Hear(Sfx sfx, Vector3 at, float pitch = 1, float strength = 1) => Sounds?.Play(sfx, new Vector2(at.X, at.Z) * PixelsPerMeter, pitch, strength);

    /// <summary>A foot touches the ground.</summary>
    internal void Step(UnitState unit, Vector3 at)
    {
        var heavy = unit.Definition.Id == Units.Guardian;
        // From high up nobody hears boots.
        Hear(heavy ? Sfx.FootstepHeavy : Sfx.FootstepLight, at, unit.Definition.Id switch { Units.Cadet => 1.15f, Units.Grunt => 0.9f, _ => 1 }, IsFarZoom ? 0.35f : 1);
    }

    // These attacks draw their own hit, so the flat hit marker stays off.
    private bool DrawsHits(int? sourceId) =>
        Shooter(sourceId) != null || (sourceId is { } id && _shellFlashes.ContainsKey(id));

    private bool OverGap(Vector3 point) => IsOverGap(new Vector2(point.X, point.Z) * PixelsPerMeter);

    /// <summary>It goes down in a row of explosions, with everything that lay on it.</summary>
    /// <param name="swapModel">Leaves the ruin in its place.</param>
    public void BridgeFell(BridgeState bridge, bool seen, Action swapModel)
    {
        _fallingBridges.Add(bridge);
        AfterTheShell(bridge.LastAttackerId, () =>
        {
            _fallingBridges.Remove(bridge);
            swapModel();
            CollapseBridge(bridge, seen);
        });
    }

    private void CollapseBridge(BridgeState bridge, bool seen)
    {
        foreach (var body in _fallen.Where(body => OverGap(body.Position)).ToArray())
        {
            body.Release();
            _fallen.Remove(body);
        }
        _blood.Remove(OverGap);
        foreach (var wreck in _wreckage.Where(wreck => OverGap(wreck.Position)).ToArray())
        {
            wreck.Release();
            _wreckage.Remove(wreck);
        }
        _bursts.RemoveScorches(OverGap);
        if (!seen) return;
        var half = bridge.Definition.Shape == "circle" ? Vector2.One * bridge.Definition.Radius : new Vector2(bridge.Definition.Size.X, bridge.Definition.Size.Y) / 2;
        var middle = Ground(new Vector2(bridge.Center.X, bridge.Center.Y));
        Hear(Sfx.BridgeFalls, middle);
        foreach (var spot in new Vector2[] { new(-0.5f, 0.3f), new(-0.2f, -0.5f), new(0, 0.2f), new(0.25f, -0.2f), new(0.5f, 0.5f) })
            _bursts.Burst(middle + new Vector3(spot.X * half.X, 0, spot.Y * half.Y) / PixelsPerMeter, 1.5f, ground: false);
    }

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
        WatchShells(state);
        view.HasIncomingTracer = state.HitFlashSeconds > 0 && DrawsHits(state.LastIncomingAttackerId);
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
            if (root is VehicleRtsModel vehicle)
            {
                foreach (var part in vehicle.Surfaces)
                    if (part is MeshInstance3D { Mesh: { } mesh } && _vehicleMeshes.Add(mesh))
                        _pendingImpactMeshes.Enqueue(mesh);
            }
        }
        // Tanks draw their own shot as well.
        view.HasOutgoingTracer = model.HasWeaponClips || state.Definition.AreaRadius > 0;
        if (!model.IsVehicle) _visibleInfantry++;
        model.Present(view, delta, this);
    }

    /// <param name="known">Whether the player can see this ground, on camera or not.</param>
    public void Forget(UnitState unit, bool known)
    {
        // He may have fired in the same step that killed him.
        WatchShells(unit);
        if (!unit.IsDestroyed)
        {
            Bury(unit, known);
            return;
        }
        // His barrel never got to flash, but the shot did its damage.
        if (Shooter(unit.EntityId)?.OwesShot(unit) == true) Fired?.Invoke(unit);
        // Whoever goes down with a bridge falls when it does.
        var at = unit.Position;
        var killer = _fallingBridges.Find(bridge => bridge.Contains(at))?.LastAttackerId ?? unit.LastIncomingAttackerId;
        AfterTheShell(killer, () => Bury(unit, known));
    }

    private void Bury(UnitState unit, bool known)
    {
        _models.Remove(unit.EntityId, out var model);
        if (unit.IsDestroyed && IsOverGap(new Vector2(unit.Position.X, unit.Position.Y)))
        {
            // He went down with a bridge.
            if (known) _bursts.Burst(Ground(new Vector2(unit.Position.X, unit.Position.Y)), 1.2f, ground: false);
            model?.Release();
            return;
        }
        if (unit.IsDestroyed && model?.Fall(unit, _blood) is { } body)
        {
            _fallen.Add(body);
            return;
        }
        if (unit.IsDestroyed && known && VehicleWrapper(unit.Definition.Id) != null)
        {
            WreckVehicle(unit, model);
            return;
        }
        // Nobody watched him fall, but the player still finds the stain later.
        if (unit.IsDestroyed && known)
        {
            var spot = Ground(new Vector2(unit.Position.X, unit.Position.Y));
            _blood.Spill(spot, FallenSoldier.ShotDirection(unit, spot), fresh: false);
        }
        model?.Release();
    }

    /// <summary>After this frame's buildings and units.</summary>
    public void AdvanceEffects(float delta)
    {
        // Godot caches the triangles on the shared mesh. Build one part per frame so the
        // first tracer needn't build an entire tank. SurfaceImpact still handles immediate hits.
        if (_pendingImpactMeshes.TryDequeue(out var mesh)) mesh.GenerateTriangleMesh();
        FireShells(delta);
        AdvanceCollapsed(delta);
        _fallen.RemoveAll(body => !body.Advance(delta));
        _blood.Advance(delta);
        AdvanceDamage(delta);
        _bursts.Advance(delta);
    }

    public void Clear()
    {
        foreach (var model in _models.Values) model.Release();
        _models.Clear();
        _pendingImpactMeshes.Clear();
        _vehicleMeshes.Clear();
        _visibleInfantry = 0;
        foreach (var body in _fallen) body.Release();
        _fallen.Clear();
        _blood.Clear();
        _shellFlashes.Clear();
        _shells.Clear();
        _dying.Clear();
        _fallingBridges.Clear();
        _rounds.Clear();
        _bursts.Clear();
        ClearDamage();
        ClearBuildings();
    }

    private static string? VehicleWrapper(string unitId) => unitId switch
    {
        Units.Rover => "RoverRts",
        Units.MediumTank => "MediumTankRts",
        Units.Tank => "HeavyTankRts",
        _ => null
    };

    private PackedScene? SceneFor(string unitId)
    {
        if (_scenes.TryGetValue(unitId, out var cached)) return cached;
        if (!unitId.StartsWith("unit_", StringComparison.Ordinal)) return null;
        var wrapper = VehicleWrapper(unitId);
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
