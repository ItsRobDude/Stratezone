using Godot;
using Stratezone.Simulation;
using Stratezone.Simulation.Content;

namespace Stratezone.Presentation.World3D;

/// <summary>Hills, cliffs, water and roads, all of it from the map's own data. Any map that has them gets this ground.</summary>
public partial class MissionLand : MissionTerrain
{
    internal const float WaterLevel = -0.38f;
    private const uint BedAndWater = 1 << 1;
    private SubViewport? _mirror;
    private Camera3D? _reflectionCamera;

    internal static bool Fits(MapDefinition map) =>
        map.HeightShapes.Count > 0 || map.Roads.Count > 0 || map.TerrainRegions.Any(LandMesh.IsWater);

    protected override void BuildLand(RtsSimulation sim, IReadOnlyDictionary<string, MissionMarkerDefinition> markers)
    {
        var land = new LandMesh(sim.Map!, sim.Ground);
        Surface.Shader = GD.Load<Shader>("res://scripts/presentation/world3d/land.gdshader");
        foreach (var mesh in land.Ground()) View.AddChild(new MeshInstance3D { Name = "Land", Mesh = mesh, MaterialOverride = Surface, Layers = BedAndWater });
        if (sim.Ground is { } ground)
        {
            var rock = new ShaderMaterial { Shader = GD.Load<Shader>("res://scripts/presentation/world3d/cliff.gdshader") };
            rock.SetShaderParameter("water_level", WaterLevel);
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
                Name = "Water", Mesh = mesh, MaterialOverride = water, Layers = BedAndWater, CastShadow = GeometryInstance3D.ShadowCastingSetting.Off
            });
    }

    internal override void UseDaylight(MissionDaylight.Profile daylight, bool high)
    {
        base.UseDaylight(daylight, high);
        if (Material is not ShaderMaterial ripples || high == (_mirror != null)) return;
        ripples.SetShaderParameter("reflect_scenery", high);
        if (!high)
        {
            ripples.SetShaderParameter("scenery", default(Variant));
            View.RemoveChild(_mirror!);
            _mirror!.QueueFree();
            _mirror = null;
            _reflectionCamera = null;
            return;
        }

        // Share the terrain world only. From below the lake we see the far bank, trees and bridges,
        // never troops or buildings in the independent unit viewport.
        _mirror = new SubViewport
        {
            Name = "LakeReflection", TransparentBg = true, HandleInputLocally = false,
            RenderTargetUpdateMode = SubViewport.UpdateMode.Disabled
        };
        View.AddChild(_mirror);
        _reflectionCamera = new Camera3D
        {
            Projection = Camera3D.ProjectionType.Orthogonal, Rotation = new(Mathf.Pi / 4, 0, 0),
            CullMask = 1, Near = 1, Far = 300,
            Environment = new Godot.Environment
            {
                AmbientLightSource = Godot.Environment.AmbientSource.Color,
                AmbientLightColor = daylight.Sky, AmbientLightEnergy = daylight.Ambient
            }
        };
        _mirror.AddChild(_reflectionCamera);
        ripples.SetShaderParameter("scenery", _mirror.GetTexture());
    }

    internal override void TraceLake(TerrainRayEffect? effect)
    {
        if (_reflectionCamera == null) return;
        // High rasterizes the far bank. Ultra uses the same half-size target and ripple coordinates,
        // with the rays providing all its color instead of drawing the terrain a second time.
        _reflectionCamera.CullMask = effect == null ? 1u : 0u;
        _reflectionCamera.Compositor = effect?.CameraPass(RayCameraPass.View.Lake);
    }

    protected override void RefreshReflections()
    {
        if (_mirror != null) _mirror.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }

    protected override void AlignWater(Camera3D camera)
    {
        if (_mirror == null || _reflectionCamera == null) return;
        _mirror.Size = View.Size / 2;
        _reflectionCamera.Size = camera.Size;
        var meters = new Vector2(camera.Size * View.Size.X / View.Size.Y, camera.Size);
        ((ShaderMaterial)Material).SetShaderParameter("lake_span", meters);
        var at = camera.Position;
        _reflectionCamera.Position = new(at.X, 2 * WaterLevel - at.Y, at.Z);
        _mirror.RenderTargetUpdateMode = SubViewport.UpdateMode.Once;
    }
}
