using Godot;
using Stratezone.Simulation.Content;
using static Stratezone.Presentation.World3D.MissionMeadow;

namespace Stratezone.Presentation.World3D;

// Authored regions own the collision. Only the arrangement inside each core is cosmetic.
internal sealed class MeadowScatter
{
    private const float SmallRock = 1.4f;
    private static readonly string[] Trees = ["conifer_broad", "scots_pine_tall", "silver_birch_clump", "sessile_oak_gnarled"];
    private readonly Dictionary<string, List<Transform3D>> _batches = [];
    private readonly Random _random = new(1642);
    private readonly List<Vector2> _trunks = [];
    private float Range(float min, float max) => Mathf.Lerp(min, max, _random.NextSingle());
    private Vector2 Offset(float length) => Vector2.FromAngle(Range(0, Mathf.Tau)) * length;

    internal static StandardMaterial3D Matte() => new()
    {
        VertexColorUseAsAlbedo = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled, Roughness = 0.93f
    };

    private void Add(string id, Vector2 point, float scale)
    {
        if (!_batches.TryGetValue(id, out var batch)) _batches[id] = batch = [];
        var basis = new Basis(Vector3.Up, Range(0, Mathf.Tau)).Scaled(Vector3.One * scale);
        batch.Add(new Transform3D(basis, new Vector3(point.X, 0, point.Y)));
    }

    public bool Build(SubViewport viewport, MapDefinition map, Vector2[] markers)
    {
        foreach (var region in map.TerrainRegions)
        {
            if (!IsCore(region)) continue;
            var center = Meters(region.Center);
            var radius = region.Radius / ScaleFactor;
            if (region.Tags.Contains("forest")) Grove(center, radius);
            else if (radius < SmallRock) Boulder(center, radius);
            else Outcrop(center, radius);
        }
        var bounds = map.PlayableBounds;
        // One clump for every 10.5 square metres, whatever size the map is.
        var clumps = (bounds.MaxX - bounds.MinX) * (bounds.MaxY - bounds.MinY) / (ScaleFactor * ScaleFactor * 10.5f);
        for (var i = 0; i < clumps; i++)
        {
            var center = new Vector2(Range(bounds.MinX, bounds.MaxX), Range(bounds.MinY, bounds.MaxY)) / ScaleFactor;
            if (markers.Any(p => p.DistanceTo(center) < 4.6f)) continue;
            var count = _random.Next(4, 12);
            for (var j = 0; j < count; j++)
                Add("grass_clump", center + Offset(Range(0, 1.82f)), Range(0.29f, 0.8f));
        }

        var leaves = new ShaderMaterial { Shader = GD.Load<Shader>("res://scripts/presentation/world3d/foliage.gdshader") };
        var rocks = new ShaderMaterial { Shader = GD.Load<Shader>("res://scripts/presentation/world3d/rock.gdshader") };
        foreach (var (id, transforms) in _batches)
        {
            var glb = $"res://assets/models/props/meadow/{id}.glb";
            var scene = MissionUnitLayer.LoadModel(glb, glb)?.Instantiate<Node3D>();
            if (scene == null) return false;
            var model = scene as MeshInstance3D ?? (MeshInstance3D)scene.FindChildren("*", "MeshInstance3D", true, false)[0];
            var batch = new MultiMesh
            {
                TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                Mesh = model.Mesh, InstanceCount = transforms.Count
            };
            for (var i = 0; i < transforms.Count; i++) batch.SetInstanceTransform(i, transforms[i] * model.Transform);
            var grass = id == "grass_clump";
            viewport.AddChild(new MultiMeshInstance3D
            {
                Name = id, Multimesh = batch,
                MaterialOverride = grass ? Matte() : Trees.Contains(id) || id == "shrub_clump" ? leaves : rocks,
                CastShadow = grass ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On
            });
            scene.Free();
        }
        return true;
    }

    // Keep ordinary editor shading for untagged shapes, including newly drawn obstacles.
    internal static bool IsCore(MapRegionDefinition region) =>
        region.Shape == "circle" && region.BlocksMovement && region.BlocksBuilding &&
        (region.Tags.Contains("forest") || region.Tags.Contains("rocks"));

    private void Grove(Vector2 center, float radius)
    {
        var main = _random.Next(Trees.Length);
        for (var i = 0; i < radius * radius * 2; i++)
        {
            var point = i == 0 ? center : center + Offset(Mathf.Sqrt(_random.NextSingle()) * (radius - 1.2f));
            if (_trunks.Any(p => p.DistanceTo(point) < 2.5f)) continue;
            _trunks.Add(point);
            var species = _random.NextSingle() < 0.55f ? main : _random.Next(Trees.Length);
            Add(Trees[species], point, Range(0.77f, 1.1f));
        }
        // Shrubs fill the shoulder. Trunks stay back from passing vehicles.
        for (var i = 0; i < radius * 5; i++)
            Add("shrub_clump", center + Offset(radius * Range(0.48f, 0.96f)), Range(0.65f, 1.4f));
    }

    // Cover for one or two soldiers. It fills the blocked circle and is about as tall as a man on his knee.
    private void Boulder(Vector2 center, float radius)
    {
        Add("boulder_round", center, radius * 0.92f);
        var low = Offset(radius * 0.5f);
        Add("boulder_low", center + low, radius * 0.36f);
        Add("boulder_low", center - low, radius * 0.32f);
        Add("rubble_scatter", center, radius * 1.05f);
    }

    private void Outcrop(Vector2 center, float radius)
    {
        Add("flat_outcrop", center, radius * 0.43f);
        Add("boulder_round", center, radius * 0.5f);
        for (var i = 0; i < 7; i++)
        {
            var axis = Vector2.FromAngle((i + Range(-0.24f, 0.24f)) * Mathf.Tau / 7);
            var id = i % 2 == 0 ? "boulder_round" : "boulder_low";
            Add(id, center + axis * radius * 0.51f, radius * Range(0.19f, 0.29f));
            Add("rubble_scatter", center + axis * radius * 0.86f, Range(0.58f, 1.1f));
            Add("shrub_clump", center + Offset(radius * 0.74f), Range(0.46f, 1.13f));
        }
    }
}
