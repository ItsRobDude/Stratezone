using Godot;
using Stratezone.Simulation;
using Stratezone.Simulation.Content;

namespace Stratezone.Presentation.World3D;

// A cached background below the existing fog and command layers. Tall crowns
// can't hide a selected soldier. Only camera and map changes redraw this pass.
public partial class MissionMeadow : Sprite2D
{
    internal const float ScaleFactor = RtsSimulation.ContentUnitScale;
    private readonly SubViewport _viewport = new()
    {
        Name = "TerrainViewport", OwnWorld3D = true, HandleInputLocally = false,
        Msaa3D = Viewport.Msaa.Msaa2X, RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled
    };
    private readonly Camera3D _camera = new()
    {
        Projection = Camera3D.ProjectionType.Orthogonal, Near = 1, Far = 300,
        Rotation = new(-Mathf.Pi / 4, 0, 0),
        Environment = new Godot.Environment
        {
            AmbientLightSource = Godot.Environment.AmbientSource.Color,
            AmbientLightColor = new("e3edff"), AmbientLightEnergy = 0.62f
        }
    };
    private readonly ShaderMaterial _ground = new();
    private readonly List<(ResourceWellState Well, MeshInstance3D Seam)> _wells = [];
    private readonly Vector4[] _pads = new Vector4[32];
    private readonly BuildingFootprint?[] _foundations = new BuildingFootprint?[32];
    private int _padCount;
    private Vector2 _spent = new(-1, -1);
    private bool _dirty = true;

    internal static Vector2 Meters(SimVector2 value) => new(value.X / ScaleFactor, value.Y / ScaleFactor);

    public bool Build(RtsSimulation sim, IReadOnlyDictionary<string, MissionMarkerDefinition> markers)
    {
        ZIndex = -9;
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
        sun.LookAt(new Vector3(0.84f, -1, -0.44f));
        var fill = new DirectionalLight3D { LightColor = new("bedbff"), LightEnergy = 0.65f };
        _viewport.AddChild(fill);
        fill.LookAt(new Vector3(-0.66f, -0.44f, 0.4f));

        _ground.Shader = GD.Load<Shader>("res://scripts/presentation/world3d/meadow.gdshader");
        _viewport.AddChild(new MeshInstance3D
        {
            Name = "Meadow", Mesh = new PlaneMesh { Size = new(330, 330) },
            Position = new(0, -0.008f, 0), MaterialOverride = _ground,
            CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
        });
        // The worn track and bore locations follow the mission after an editor reload.
        Vector2 Mark(string id) => Meters(markers[id].Position);
        _ground.SetShaderParameter("base", Mark("player_base"));
        _ground.SetShaderParameter("foe", Mark("enemy_base"));
        _ground.SetShaderParameter("crossing", (Mark("enemy_defense") + Mark("enemy_defense_south")) / 2);
        _ground.SetShaderParameter("rally", Mark("enemy_rally"));
        foreach (var well in sim.ResourceWells)
        {
            var seam = new MeshInstance3D
            {
                Name = $"Bore_{well.Definition.Id}", Position = MissionUnitLayer.Ground(new(well.Position.X, well.Position.Y)),
                Mesh = OreSeam.Build(false), MaterialOverride = MeadowScatter.Matte()
            };
            _viewport.AddChild(seam);
            _wells.Add((well, seam));
        }
        _ground.SetShaderParameter("home", Meters(_wells[0].Well.Position));
        _ground.SetShaderParameter("contested", Meters(_wells[1].Well.Position));
        return new MeadowScatter().Build(_viewport, sim.Map!, markers.Values.Select(m => Meters(m.Position)).ToArray());
    }

    public void UpdateGround(RtsSimulation sim)
    {
        var spent = new Vector2(_wells[0].Well.IsDepleted ? 1 : 0, _wells[1].Well.IsDepleted ? 1 : 0);
        if (_spent != spent)
        {
            for (var i = 0; i < _wells.Count; i++)
                if (spent[i] != 0 && spent[i] != _spent[i]) _wells[i].Seam.Mesh = OreSeam.Build(true);
            _spent = spent;
            _ground.SetShaderParameter("depleted", spent);
            _dirty = true;
        }

        // Cosmetic scuffing only. Never paint the location of a hidden structure.
        var count = 0;
        var changed = false;
        foreach (var building in sim.Buildings)
        {
            if (building.IsDestroyed || (building.FactionId == ContentIds.Factions.PrivateMilitary &&
                !sim.IsVisibleToFaction(ContentIds.Factions.PlayerExpedition, building.Position))) continue;
            if (_foundations[count] != building.Footprint)
            {
                _foundations[count] = building.Footprint;
                _pads[count] = Pad(building.Footprint);
                changed = true;
            }
            if (++count == _pads.Length) break;
        }
        if (changed || _padCount != count)
        {
            _padCount = count;
            _ground.SetShaderParameter("pad_count", count);
            _ground.SetShaderParameter("pads", _pads);
            _dirty = true;
        }
    }

    private static Vector4 Pad(BuildingFootprint footprint)
    {
        var min = Meters(footprint.Origin);
        var max = min;
        foreach (var part in footprint.Parts)
        {
            if (part.IsCircle)
            {
                var offset = Vector2.One * part.Radius / ScaleFactor;
                min = min.Min(Meters(part.Center) - offset);
                max = max.Max(Meters(part.Center) + offset);
                continue;
            }
            foreach (var point in part.Points)
            {
                min = min.Min(Meters(point));
                max = max.Max(Meters(point));
            }
        }
        var center = (min + max) / 2;
        var half = (max - min) / 2;
        return new Vector4(center.X, center.Y, half.X, half.Y);
    }

    public void Align(MissionUnitLayer units)
    {
        var size = (Vector2I)GetViewportRect().Size;
        if (size.X < 2 || size.Y < 2) return;
        if (!_dirty && _viewport.Size == size && GlobalPosition == units.GlobalPosition && Scale == units.Scale) return;
        _viewport.Size = size;
        GlobalPosition = units.GlobalPosition;
        Scale = units.Scale;
        _camera.Size = size.Y * Scale.X / ScaleFactor;
        _camera.Position = MissionUnitLayer.Ground(GlobalPosition) + new Vector3(0, 100, 100);
        _viewport.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        _dirty = false;
    }
}
