using Godot;
using Stratezone.Simulation;
using Buildings = Stratezone.Simulation.ContentIds.Buildings;

namespace Stratezone.Presentation.World3D;

public partial class MissionUnitLayer
{
    private sealed record Structure(string Id, Node3D Root, MeshInstance3D[] Meshes)
    {
        public Finish? Applied { get; set; }
        public Blaze Blaze { get; } = FiresOn(Id, Meshes);
        public int Stage { get; set; }
        /// <summary>Whether it was on camera in the last frame.</summary>
        public bool Seen { get; set; }
        public bool Falling { get; set; }
        public float Height { get; } = Meshes.Max(mesh => (mesh.Transform * mesh.GetAabb()).End.Y);
    }

    private readonly record struct Finish(bool Enemy, bool Offline, bool Flashing, bool Depleted);
    private const float CollapsedSeconds = 0.5f;
    private readonly Dictionary<int, Structure> _structures = [];
    private readonly List<(int Id, float SecondsLeft)> _collapsed = [];
    private readonly Dictionary<string, BuildingSilhouette> _silhouettes = [];
    private readonly Dictionary<(StandardMaterial3D, Finish), StandardMaterial3D> _finishes = [];
    private Structure? _preview;
    private readonly List<MeshInstance3D> _beams = [];
    private readonly List<MeshInstance3D> _cables = [];
    private readonly Dictionary<int, BuildingState> _linkEndpoints = [];

    internal Vector3? MiddleOf(int buildingId) => _structures.TryGetValue(buildingId, out var building) ? building.Root.Position : null;

    internal Vector3 BuildingImpact(int id, Vector3 muzzle, Vector3 target) =>
        _structures.TryGetValue(id, out var building) && (building.Root.Visible || _collapsed.Exists(gone => gone.Id == id))
            ? SurfaceImpact(building.Meshes, muzzle, target) : target;

    private PackedScene? BuildingScene(string id)
    {
        if (_scenes.TryGetValue(id, out var scene)) return scene;
        var path = id switch
        {
            Buildings.ColonyHub => "colony_hub/colony_hub_study",
            Buildings.Barracks => "field_buildings/barracks",
            Buildings.PowerPlant => "field_buildings/power_plant",
            Buildings.Pylon => "field_buildings/pylon",
            Buildings.ExtractorRefinery => "field_buildings/extractor_refinery",
            Buildings.DefenseTower => "field_buildings/defense_tower",
            Buildings.GunTower => "field_buildings/gun_tower",
            Buildings.RocketTower => "field_buildings/rocket_tower",
            _ => null
        };
        var glb = $"res://assets/models/studies/{path}.glb";
        return _scenes[id] = path == null ? null : LoadModel(glb, glb);
    }

    private Structure InstantiateBuilding(PackedScene scene, string id, string name)
    {
        var root = scene.Instantiate<Node3D>();
        root.Name = name;
        _viewport.AddChild(root);
        var meshes = root.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().ToList();
        if (root is MeshInstance3D mesh) meshes.Add(mesh);
        return new Structure(id, root, meshes.ToArray());
    }

    /// <summary>Before the units, whose shots end on these walls.</summary>
    public void PlaceBuilding(GreyboxBuilding view, BuildingState state, bool editing, bool enabled)
    {
        var key = state.EntityId;
        var id = state.Definition.Id;
        if (_structures.TryGetValue(key, out var model) && model.Id != id)
        {
            // A tower upgrade keeps its entity and wall links, but replaces the whole model.
            ForgetBuilding(key);
            model = null;
        }
        if (editing || !enabled || !view.Visible || BuildingScene(id) is not { } scene)
        {
            if (model != null) model.Root.Visible = false;
            view.SetModel(null, editing);
            return;
        }
        if (model == null)
        {
            model = InstantiateBuilding(scene, id, $"Structure_{key}_{id}");
            _structures.Add(key, model);
            ClearRubbleUnder(state);
            if (!_silhouettes.ContainsKey(id))
                _silhouettes.Add(id, new BuildingSilhouette(model.Root, model.Meshes));
        }
        model.Root.Position = Ground(new Vector2(state.Position.X, state.Position.Y));
        model.Root.Visible = true;
        model.Stage = Blaze.Stage(state.Health, state.Definition.Health);
        view.SetModel(_silhouettes[id], false);
    }

    /// <summary>After the units, because it depends on who draws a hit.</summary>
    public void FinishBuilding(GreyboxBuilding view, BuildingState state)
    {
        var shooter = state.HitFlashSeconds > 0 ? Shooter(state.LastIncomingAttackerId) : null;
        view.HasIncomingTracer = state.HitFlashSeconds > 0 && DrawsHits(state.LastIncomingAttackerId);
        if (!_structures.TryGetValue(state.EntityId, out var model) || !model.Root.Visible) return;
        var finish = new Finish(state.FactionId == ContentIds.Factions.PrivateMilitary,
            state.Definition.RequiresPower && !state.IsPowered,
            // A tank shell explodes on the wall, and nothing may cover that up.
            shooter?.ImpactVisible ?? (state.HitFlashSeconds > 0 && !view.HasIncomingTracer), view.WellDepleted);
        if (model.Applied == finish) return;
        model.Applied = finish;
        foreach (var mesh in model.Meshes)
        for (int i = 0; i < mesh.Mesh.GetSurfaceCount(); i++)
        {
            if (mesh.Mesh.SurfaceGetMaterial(i) is StandardMaterial3D source)
                mesh.SetSurfaceOverrideMaterial(i, finish == default ? null : MaterialFor(source, finish));
        }
    }

    private StandardMaterial3D MaterialFor(StandardMaterial3D source, Finish finish)
    {
        if (_finishes.TryGetValue((source, finish), out var cached)) return cached;
        var material = (StandardMaterial3D)source.Duplicate();
        var glass = source.ResourceName == "SZ_Hub_Glass";
        var illuminated = glass || source.ResourceName is "SZ_Hub_Team" or "FieldLight";
        if (finish.Enemy && illuminated)
        {
            material.VertexColorUseAsAlbedo = false;
            material.AlbedoColor = new Color(glass ? "9f3030" : "e55842");
            material.Emission = new Color("ef412d");
        }
        else if (finish.Enemy) material.AlbedoColor *= new Color("ffaca1");
        if (finish.Offline || (illuminated && finish.Depleted))
        {
            material.EmissionEnabled = false;
            material.AlbedoColor *= new Color(illuminated ? "33373b" : "948e88");
        }
        if (finish.Flashing)
        {
            material.EmissionEnabled = true;
            material.Emission = new Color("ff8c51");
            // Only a hint, so the hits themselves stay visible.
            material.EmissionEnergyMultiplier = 0.14f;
        }
        return _finishes[(source, finish)] = material;
    }

    public void PreviewBuilding(string? id, Vector2 position, bool legal)
    {
        if (_preview != null && _preview.Id != id)
        {
            _viewport.RemoveChild(_preview.Root);
            _preview.Root.QueueFree();
            _preview = null;
        }
        if (id == null || BuildingScene(id) is not { } scene) return;
        if (_preview == null)
        {
            _preview = InstantiateBuilding(scene, id, "PlacementModel");
            foreach (var mesh in _preview.Meshes)
            {
                mesh.CastShadow = GeometryInstance3D.ShadowCastingSetting.Off;
                mesh.Transparency = 0.43f;
                mesh.MaterialOverlay = new StandardMaterial3D
                {
                    ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded,
                    Transparency = BaseMaterial3D.TransparencyEnum.Alpha
                };
            }
        }
        _preview.Root.Position = Ground(position);
        foreach (var mesh in _preview.Meshes)
            ((StandardMaterial3D)mesh.MaterialOverlay).AlbedoColor = new Color(legal ? "48ff9540" : "ff464670");
    }

    // The map draws the blocking line at ground level. A second line between
    // emitters keeps north-south connections visible behind the nearer tower.
    // Links follow what the player knows, not the camera: one end is often off screen.
    public void PresentLinks(RtsSimulation sim)
    {
        var known = _linkEndpoints;
        known.Clear();
        foreach (var building in sim.Buildings)
        {
            if (building.IsDestroyed || BuildingScene(building.Definition.Id) == null) continue;
            if (building.FactionId == ContentIds.Factions.PrivateMilitary &&
                !sim.IsVisibleToFaction(ContentIds.Factions.PlayerExpedition, building.Position)) continue;
            known.Add(building.EntityId, building);
        }
        var count = 0;
        foreach (var wall in sim.EnergyWalls)
            Connect(_beams, "WallBeam", ref count, known, wall.StartAnchorEntityId, wall.EndAnchorEntityId, 0.12f, "ff7156", "74edff");
        for (; count < _beams.Count; count++) _beams[count].Visible = false;
        count = 0;
        foreach (var link in sim.PowerLinks)
            Connect(_cables, "PowerCable", ref count, known, link.StartEntityId, link.EndEntityId, 0.08f, "e8604c", "4fc3f0");
        for (; count < _cables.Count; count++) _cables[count].Visible = false;
    }

    private void Connect(List<MeshInstance3D> pool, string name, ref int count, Dictionary<int, BuildingState> known,
        int from, int to, float width, string enemyColor, string playerColor)
    {
        if (!known.TryGetValue(from, out var a) || !known.TryGetValue(to, out var b)) return;
        if (count == pool.Count)
        {
            var emitter = new MeshInstance3D
            {
                Name = $"{name}_{count}", Mesh = new BoxMesh(),
                MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
                CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            };
            _viewport.AddChild(emitter);
            pool.Add(emitter);
        }
        var beam = pool[count++];
        var (start, end) = (Emitter(a), Emitter(b));
        beam.LookAtFromPosition((start + end) / 2, end);
        beam.Scale = new Vector3(width, width, start.DistanceTo(end));
        ((StandardMaterial3D)beam.MaterialOverride).AlbedoColor =
            new Color(a.FactionId == ContentIds.Factions.PrivateMilitary ? enemyColor : playerColor);
        beam.Visible = true;
    }

    private static Vector3 Emitter(BuildingState building) =>
        Ground(new Vector2(building.Position.X, building.Position.Y)) + Vector3.Up * building.Definition.Id switch
        {
            Buildings.Pylon => 5.9f,
            Buildings.PowerPlant => 4.5f,
            _ => 4.28f
        };

    /// <summary>
    /// It falls down and leaves rubble. The shot that did it, and any other on its way, still ends on its walls.
    /// </summary>
    /// <param name="known">Whether the player can see this ground, on camera or not.</param>
    public void CollapseBuilding(BuildingState building, bool known) =>
        AfterTheShell(building.LastIncomingAttackerId, () => Collapse(building, known));

    private void Collapse(BuildingState building, bool known)
    {
        var id = building.EntityId;
        _structures.TryGetValue(id, out var model);
        if (known && BuildingScene(building.Definition.Id) != null)
        {
            BlowUp(building, model?.Height ?? 3);
            LeaveRubble(building);
        }
        if (model?.Root.Visible == true)
        {
            model.Falling = true;
            _collapsed.Add((id, CollapsedSeconds));
        }
        else ForgetBuilding(id);
    }

    private void AdvanceCollapsed(float delta)
    {
        for (var i = _collapsed.Count - 1; i >= 0; i--)
        {
            var (id, left) = _collapsed[i];
            _collapsed[i] = (id, left - delta);
            var fallen = (CollapsedSeconds - left + delta) / FallSeconds;
            if (_structures.TryGetValue(id, out var model))
            {
                model.Root.Visible = fallen < 1;
                model.Root.Scale = new Vector3(1, Mathf.Max(1 - fallen * fallen, 0.05f), 1);
            }
            if (left > delta) continue;
            _collapsed.RemoveAt(i);
            ForgetBuilding(id);
        }
    }

    private void ForgetBuilding(int id)
    {
        if (!_structures.Remove(id, out var model)) return;
        _viewport.RemoveChild(model.Root);
        model.Root.QueueFree();
    }

    private void ClearBuildings()
    {
        _linkEndpoints.Clear();
        foreach (var beam in _beams.Concat(_cables)) beam.Visible = false;
        PreviewBuilding(null, default, false);
        _collapsed.Clear();
        foreach (var id in _structures.Keys.ToArray()) ForgetBuilding(id);
    }
}
