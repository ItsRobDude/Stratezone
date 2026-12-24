using Godot;
using Stratezone.Simulation;
using Stratezone.Simulation.Content;

namespace Stratezone.Presentation.World3D;

/// <summary>Hills, cliffs, water and roads, all of it from the map's own data. Any map that has them gets this ground.</summary>
public partial class MissionLand : MissionTerrain
{
    internal const float WaterLevel = -0.38f;

    internal static bool Fits(MapDefinition map) =>
        map.HeightShapes.Count > 0 || map.Roads.Count > 0 || map.TerrainRegions.Any(LandMesh.IsWater);

    protected override void BuildLand(RtsSimulation sim, IReadOnlyDictionary<string, MissionMarkerDefinition> markers)
    {
        var land = new LandMesh(sim.Map!, sim.Ground);
        Surface.Shader = GD.Load<Shader>("res://scripts/presentation/world3d/land.gdshader");
        foreach (var mesh in land.Ground()) View.AddChild(new MeshInstance3D { Name = "Land", Mesh = mesh, MaterialOverride = Surface });
        if (sim.Ground is { } ground)
        {
            var rock = new ShaderMaterial { Shader = GD.Load<Shader>("res://scripts/presentation/world3d/cliff.gdshader") };
            foreach (var mesh in new CliffRocks(ground, new Crags(sim.Map!), sim.Map!).Build()) View.AddChild(new MeshInstance3D { Name = "Cliff", Mesh = mesh, MaterialOverride = rock });
        }
        if (!sim.Map!.TerrainRegions.Any(LandMesh.IsWater)) return;
        // Keep the visible surface in the cached image's alpha channel. Opaque scenery masks the ripples for free.
        View.TransparentBg = true;
        var ripples = new ShaderMaterial { Shader = GD.Load<Shader>("res://scripts/presentation/world3d/ripples.gdshader") };
        ripples.SetShaderParameter("pixels_per_meter", ScaleFactor);
        ripples.SetShaderParameter("water_level", WaterLevel);
        Material = ripples;
        var water = new ShaderMaterial
        {
            Shader = GD.Load<Shader>("res://scripts/presentation/world3d/lake.gdshader"),
            NextPass = new ShaderMaterial
            {
                Shader = GD.Load<Shader>("res://scripts/presentation/world3d/lake_mask.gdshader"),
                RenderPriority = 1
            }
        };
        foreach (var mesh in land.Water(WaterLevel))
            View.AddChild(new MeshInstance3D
            {
                Name = "Water", Mesh = mesh, MaterialOverride = water, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
    }
}
