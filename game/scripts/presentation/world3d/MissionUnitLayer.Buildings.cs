using Godot;
using Stratezone.Simulation;
using Buildings = Stratezone.Simulation.ContentIds.Buildings;

namespace Stratezone.Presentation.World3D;

public partial class MissionUnitLayer
{
    private sealed record Structure(string Id, Node3D Root, MeshInstance3D[] Meshes)
    {
        public Finish? Applied { get; set; }
    }

    private readonly record struct Finish(bool Enemy, bool Offline, bool Flashing, bool Depleted);
    private readonly Dictionary<int, Structure> _structures = [];
    private readonly Dictionary<string, BuildingSilhouette> _silhouettes = [];
    private readonly Dictionary<(StandardMaterial3D, Finish), StandardMaterial3D> _finishes = [];
    private Structure? _preview;
    private readonly List<MeshInstance3D> _beams = [];

    internal Vector3 BuildingImpact(int id, Vector3 muzzle, Vector3 target) =>
        _structures.TryGetValue(id, out var building) && building.Root.Visible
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

    public void PresentBuilding(GreyboxBuilding view, BuildingState state, bool editing, bool enabled)
    {
        var shooter = state.HitFlashSeconds > 0 ? Shooter(state.LastIncomingAttackerId) : null;
        view.HasIncomingTracer = shooter != null;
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
            if (!_silhouettes.ContainsKey(id))
                _silhouettes.Add(id, new BuildingSilhouette(model.Root, model.Meshes));
        }
        model.Root.Position = Ground(view.Position);
        model.Root.Visible = true;
        view.SetModel(_silhouettes[id], false);
        var finish = new Finish(state.FactionId == ContentIds.Factions.PrivateMilitary,
            state.Definition.RequiresPower && !state.IsPowered,
            state.HitFlashSeconds > 0 && (shooter == null || shooter.ImpactVisible), view.WellDepleted);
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
            material.EmissionEnergyMultiplier = 0.45f;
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
    public void PresentWalls(IReadOnlyList<EnergyWallSegment> walls)
    {
        int count = 0;
        foreach (var wall in walls)
        {
            if (!_structures.TryGetValue(wall.StartAnchorEntityId, out var a) || !a.Root.Visible ||
                !_structures.TryGetValue(wall.EndAnchorEntityId, out var b) || !b.Root.Visible) continue;
            if (count == _beams.Count)
            {
                var emitter = new MeshInstance3D
                {
                    Name = $"WallBeam_{count}", Mesh = new BoxMesh(),
                    MaterialOverride = new StandardMaterial3D { ShadingMode = BaseMaterial3D.ShadingModeEnum.Unshaded },
                    CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
                };
                _viewport.AddChild(emitter);
                _beams.Add(emitter);
            }
            var beam = _beams[count++];
            var span = b.Root.Position - a.Root.Position;
            beam.Position = (a.Root.Position + b.Root.Position) * 0.5f + Vector3.Up * 4.28f;
            beam.Rotation = Vector3.Up * Mathf.Atan2(span.X, span.Z);
            beam.Scale = new Vector3(0.12f, 0.105f, span.Length());
            ((StandardMaterial3D)beam.MaterialOverride).AlbedoColor = new Color(a.Applied?.Enemy == true ? "ff7156" : "74edff");
            beam.Visible = true;
        }
        for (; count < _beams.Count; count++) _beams[count].Visible = false;
    }

    public void ForgetBuilding(int id)
    {
        if (!_structures.Remove(id, out var model)) return;
        _viewport.RemoveChild(model.Root);
        model.Root.QueueFree();
    }

    private void ClearBuildings()
    {
        foreach (var beam in _beams) beam.Visible = false;
        PreviewBuilding(null, default, false);
        foreach (var id in _structures.Keys.ToArray()) ForgetBuilding(id);
    }
}
