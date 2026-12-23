using Godot;
using Stratezone.Simulation;
using Stratezone.Simulation.Content;
using static Stratezone.Presentation.World3D.MissionTerrain;

namespace Stratezone.Presentation.World3D;

// Authored regions own the collision. Only the arrangement inside each core is cosmetic.
internal sealed class MeadowScatter(HeightField? ground)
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

    private static SimVector2 OnMap(Vector2 meters) => new(meters.X * ScaleFactor, meters.Y * ScaleFactor);

    private void Add(string id, Vector2 point, float scale, float sunk = 0)
    {
        if (!_batches.TryGetValue(id, out var batch)) _batches[id] = batch = [];
        var basis = new Basis(Vector3.Up, Range(0, Mathf.Tau)).Scaled(Vector3.One * scale);
        batch.Add(new Transform3D(basis, new Vector3(point.X, (ground?.HeightAt(OnMap(point)) ?? 0) - sunk, point.Y)));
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
            if (markers.Any(p => p.DistanceTo(center) < 4.6f) || IsBare(map, center)) continue;
            var count = _random.Next(4, 12);
            for (var j = 0; j < count; j++)
                Add("grass_clump", center + Offset(Range(0, 1.82f)), Range(0.29f, 0.8f));
        }

        CliffFoot(map);
        foreach (var lake in map.TerrainRegions) if (LandMesh.IsWater(lake)) Shore(map, lake.Outline!);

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

    // No grass on rock, in the water or in the wheel tracks. The clump it belongs to is about two meters wide.
    private bool IsBare(MapDefinition map, Vector2 at)
    {
        var point = OnMap(at);
        return ground?.IsTooSteepToWalk(point) == true ||
            map.TerrainRegions.Any(region => LandMesh.IsWater(region) && region.Contains(point, 2.2f * ScaleFactor)) ||
            map.Roads.Any(road => road.Points.Zip(road.Points.Skip(1)).Any(part =>
                SimulationGeometry.DistancePointToSegment(point, part.First, part.Second) < road.Width * 0.5f + ScaleFactor));
    }

    // Fallen rocks along the foot of the cliffs. CliffRocks builds the cliffs themselves.
    private void CliffFoot(MapDefinition map)
    {
        if (ground == null) return;
        var bounds = map.PlayableBounds;
        for (var y = bounds.MinY / ScaleFactor; y < bounds.MaxY / ScaleFactor; y++)
            for (var x = bounds.MinX / ScaleFactor; x < bounds.MaxX / ScaleFactor; x++)
            {
                var at = new Vector2(x, y) + Offset(Range(0, 0.5f));
                // Steep a step uphill and level here.
                if (ground.IsTooSteepToWalk(OnMap(at)) || !ground.IsTooSteepToWalk(OnMap(at + Vector2.Up * 0.8f)) ||
                    ground.HeightAt(OnMap(at + Vector2.Up)) < ground.HeightAt(OnMap(at)) || _random.NextSingle() < 0.45f) continue;
                var scale = Range(0.2f, 0.6f);
                Add(_random.NextSingle() < 0.5f ? "boulder_round" : "boulder_low", at, scale, scale * 0.25f);
                if (_random.NextSingle() < 0.35f) Add("rubble_scatter", at + Offset(0.6f), Range(0.4f, 0.8f), 0.05f);
                if (_random.NextSingle() < 0.3f) Add("shrub_clump", at + Offset(0.7f), Range(0.4f, 0.9f));
            }
    }

    private void Shore(MapDefinition map, MapPolygon lake)
    {
        foreach (var (start, end) in lake.Edges)
        {
            var (from, to) = (Meters(start), Meters(end));
            for (var along = Range(0, 2.4f); along < from.DistanceTo(to); along += Range(1.2f, 4.2f))
            {
                var at = from.MoveToward(to, along) + Offset(Range(0, 0.5f));
                // Room for the bridges, which meet the bank here.
                if (map.MapObjects.Any(bridge => bridge.DistanceTo(OnMap(at)) < 1.6f * ScaleFactor)) continue;
                var scale = Range(0.25f, 0.75f);
                Add(_random.NextSingle() < 0.5f ? "boulder_round" : "boulder_low", at, scale, 0.25f + scale * 0.2f);
                if (_random.NextSingle() < 0.4f) Add("rubble_scatter", at + Offset(0.8f), Range(0.3f, 0.6f), 0.15f);
            }
        }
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
