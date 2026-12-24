using Godot;
using Stratezone.Simulation;
using Stratezone.Simulation.Content;

namespace Stratezone.Presentation.World3D;

/// <summary>
/// The 3D ground of a mission, a cached background below the fog and command layers. Tall crowns can't hide a selected
/// soldier. Only camera and map changes redraw this pass.
/// </summary>
public abstract partial class MissionTerrain : Sprite2D
{
    internal const float ScaleFactor = RtsSimulation.ContentUnitScale;
    private const int MaxWells = 8; // Matches ground.gdshaderinc.
    protected readonly SubViewport View = new()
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
    /// <summary>A shader that includes ground.gdshaderinc.</summary>
    protected readonly ShaderMaterial Surface = new();
    private readonly List<(ResourceWellState Well, MeshInstance3D Seam)> _wells = [];
    private readonly BridgeModels _bridges = new();
    private readonly Vector3[] _wellMarks = new Vector3[MaxWells];
    private readonly Vector4[] _pads = new Vector4[40]; // Matches ground.gdshaderinc. The ends of the bridges come first.
    private readonly BuildingFootprint?[] _foundations = new BuildingFootprint?[40];
    private int _padCount;
    private bool _dirty = true;

    public IReadOnlyList<BridgeState> FallenBridges => _bridges.Fallen;

    internal static Vector2 Meters(SimVector2 value) => new(value.X / ScaleFactor, value.Y / ScaleFactor);

    /// <summary>False when the models are missing. Source-only checkouts can run the game with the map's 2D regions.</summary>
    public bool Build(RtsSimulation sim, IReadOnlyDictionary<string, MissionMarkerDefinition> markers)
    {
        ZIndex = -9;
        AddChild(View);
        Texture = View.GetTexture();
        View.AddChild(_camera);
        var sun = new DirectionalLight3D
        {
            LightColor = new("fff1db"), LightEnergy = 1.55f, ShadowEnabled = true,
            DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
            DirectionalShadowMaxDistance = 230, ShadowBias = 0.025f, ShadowNormalBias = 0.6f
        };
        View.AddChild(sun);
        sun.LookAt(new Vector3(0.84f, -1, -0.44f));
        var fill = new DirectionalLight3D { LightColor = new("bedbff"), LightEnergy = 0.65f };
        View.AddChild(fill);
        fill.LookAt(new Vector3(-0.66f, -0.44f, 0.4f));

        foreach (var well in sim.ResourceWells.Take(MaxWells))
        {
            var at = Meters(well.Position);
            var seam = new MeshInstance3D
            {
                Name = $"Bore_{well.Definition.Id}", Position = new Vector3(at.X, sim.Ground?.HeightAt(well.Position) ?? 0, at.Y),
                Mesh = OreSeam.Build(false), MaterialOverride = MeadowScatter.Matte()
            };
            View.AddChild(seam);
            _wellMarks[_wells.Count] = new Vector3(at.X, at.Y, 0);
            _wells.Add((well, seam));
        }
        Surface.SetShaderParameter("well_count", _wells.Count);
        Surface.SetShaderParameter("wells", _wellMarks);
        BuildLand(sim, markers);
        if (!_bridges.Build(View, sim)) return false;
        _bridges.Approaches.CopyTo(_pads);
        return new MeadowScatter(sim.Ground).Build(View, sim.Map!, markers.Values.Select(m => Meters(m.Position)).ToArray(),
            sim.ResourceWells.Select(well => Meters(well.Position)));
    }

    protected abstract void BuildLand(RtsSimulation sim, IReadOnlyDictionary<string, MissionMarkerDefinition> markers);

    public void Collapse(BridgeState bridge)
    {
        _bridges.Collapse(bridge);
        _dirty = true;
    }

    public void UpdateGround(RtsSimulation sim)
    {
        _dirty |= _bridges.Update();
        for (var i = 0; i < _wells.Count; i++)
        {
            if (!_wells[i].Well.IsDepleted || _wellMarks[i].Z != 0) continue;
            _wells[i].Seam.Mesh = OreSeam.Build(true);
            _wellMarks[i].Z = 1;
            Surface.SetShaderParameter("wells", _wellMarks);
            _dirty = true;
        }

        // Cosmetic scuffing only. Never paint the location of a hidden structure.
        var count = _bridges.Approaches.Count;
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
            Surface.SetShaderParameter("pad_count", count);
            Surface.SetShaderParameter("pads", _pads);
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
        if (!_dirty && View.Size == size && GlobalPosition == units.GlobalPosition && Scale == units.Scale) return;
        View.Size = size;
        GlobalPosition = units.GlobalPosition;
        Scale = units.Scale;
        _camera.Size = size.Y * Scale.X / ScaleFactor;
        _camera.Position = MissionUnitLayer.Flat(GlobalPosition) + new Vector3(0, 100, 100);
        View.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
        _dirty = false;
    }
}
