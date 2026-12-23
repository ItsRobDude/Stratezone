using Godot;
using Stratezone.Simulation;
using Stratezone.Simulation.Content;
using static Stratezone.Presentation.World3D.MissionTerrain;

namespace Stratezone.Presentation.World3D;

// Authored regions own the collision. Only the arrangement inside each core is cosmetic.
internal sealed class MeadowScatter(HeightField? ground)
{
    private const float SmallRock = 1.4f;
    private Flora _flora = Flora.Meadow;
    private Crags? _crags;
    // One batch for each model and tile of the map, so the camera only draws the tiles it sees.
    private const float Tile = 24;
    private readonly Dictionary<(string Id, Vector2I Tile), List<Transform3D>> _batches = [];
    private readonly Random _random = new(1642);
    private readonly List<Vector2> _trunks = [];
    private float Range(float min, float max) => Mathf.Lerp(min, max, _random.NextSingle());
    private Vector2 Offset(float length) => Vector2.FromAngle(Range(0, Mathf.Tau)) * length;

    internal static StandardMaterial3D Matte() => new()
    {
        VertexColorUseAsAlbedo = true, CullMode = BaseMaterial3D.CullModeEnum.Disabled, Roughness = 0.93f
    };

    private static SimVector2 OnMap(Vector2 meters) => new(meters.X * ScaleFactor, meters.Y * ScaleFactor);

    private void Add(string id, Vector2 point, float scale, float sunk = 0) =>
        Place(id, point, scale, (ground?.HeightAt(OnMap(point)) ?? 0) + (_crags?.Rise(point) ?? 0) - sunk);

    private void Place(string id, Vector2 point, float scale, float height)
    {
        var key = (id, new Vector2I(Mathf.FloorToInt(point.X / Tile), Mathf.FloorToInt(point.Y / Tile)));
        if (!_batches.TryGetValue(key, out var batch)) _batches[key] = batch = [];
        var basis = new Basis(Vector3.Up, Range(0, Mathf.Tau)).Scaled(Vector3.One * scale);
        batch.Add(new Transform3D(basis, new Vector3(point.X, height, point.Y)));
    }

    public bool Build(SubViewport viewport, MapDefinition map, Vector2[] markers, IEnumerable<Vector2> wells)
    {
        _flora = Flora.For(map.Biome);
        _crags = ground is null ? null : new Crags(map);
        foreach (var region in map.TerrainRegions)
        {
            if (!IsCore(region)) continue;
            var center = Meters(region.Center);
            var radius = region.Radius / ScaleFactor;
            if (region.Tags.Contains("forest")) Grove(center, radius);
            else if (_crags?.Covers(center) == true) Crag(center, radius);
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

        Cliffs(map);
        foreach (var lake in map.TerrainRegions) if (LandMesh.IsWater(lake)) { Shore(map, lake.Outline!); Lilies(map, lake.Outline!); }
        foreach (var bridge in map.MapObjects) if (bridge.IsBridge && bridge.Shape == "rect") Corners(map, bridge);
        if (_flora.StonyWells) foreach (var well in wells) Stones(well);

        var leaves = new ShaderMaterial { Shader = GD.Load<Shader>("res://scripts/presentation/world3d/foliage.gdshader") };
        var rocks = new ShaderMaterial { Shader = GD.Load<Shader>("res://scripts/presentation/world3d/rock.gdshader") };
        if (_flora.GreyRock) rocks.SetShaderParameter("grey", 1);
        foreach (var plants in _batches.GroupBy(batch => batch.Key.Id))
        {
            var id = plants.Key;
            var glb = $"res://assets/models/props/{(id.Contains('/') ? id : $"meadow/{id}")}.glb";
            var scene = MissionUnitLayer.LoadModel(glb, glb)?.Instantiate<Node3D>();
            if (scene == null) return false;
            var model = scene as MeshInstance3D ?? (MeshInstance3D)scene.FindChildren("*", "MeshInstance3D", true, false)[0];
            var small = id is "grass_clump" or "fern_clump" or "tussock_rush_clump" or "lily_pads";
            var rock = id is "boulder_round" or "boulder_low" or "flat_outcrop" or "rubble_scatter";
            Material material = small || id is "fallen_log" or "tree_stump" ? Matte() : rock ? rocks : leaves;
            foreach (var ((_, tile), transforms) in plants)
            {
                var batch = new MultiMesh
                {
                    TransformFormat = MultiMesh.TransformFormatEnum.Transform3D,
                    Mesh = model.Mesh, InstanceCount = transforms.Count
                };
                for (var i = 0; i < transforms.Count; i++) batch.SetInstanceTransform(i, transforms[i] * model.Transform);
                viewport.AddChild(new MultiMeshInstance3D
                {
                    Name = $"{id.GetFile()}_{tile.X}_{tile.Y}", Multimesh = batch, MaterialOverride = material,
                    CastShadow = small ? GeometryInstance3D.ShadowCastingSetting.Off : GeometryInstance3D.ShadowCastingSetting.On
                });
            }
            scene.Free();
        }
        return true;
    }

    // No grass on rock, in the water or in the wheel tracks. The clump it belongs to is about two meters wide.
    private bool IsBare(MapDefinition map, Vector2 at)
    {
        var point = OnMap(at);
        return ground?.IsTooSteepToWalk(point) == true || _crags?.Covers(at) == true ||
            map.TerrainRegions.Any(region => LandMesh.IsWater(region) && region.Contains(point, 2.2f * ScaleFactor)) ||
            map.Roads.Any(road => road.Points.Zip(road.Points.Skip(1)).Any(part =>
                SimulationGeometry.DistancePointToSegment(point, part.First, part.Second) < road.Width * 0.5f + ScaleFactor));
    }

    // Trees that cling to the cliffs and fallen rocks along the foot. CliffRocks builds the cliffs themselves.
    private void Cliffs(MapDefinition map)
    {
        if (ground == null) return;
        var bounds = map.PlayableBounds;
        for (var y = bounds.MinY / ScaleFactor; y < bounds.MaxY / ScaleFactor; y++)
            for (var x = bounds.MinX / ScaleFactor; x < bounds.MaxX / ScaleFactor; x++)
            {
                var at = new Vector2(x, y) + Offset(Range(0, 0.5f));
                if (_flora.OnCliffs > 0 && ground.IsTooSteepToWalk(OnMap(at)) && _random.NextSingle() < _flora.OnCliffs)
                {
                    var tree = _flora.Trees[_random.Next(_flora.Trees.Length)];
                    Add(tree.Model, at, Range(tree.Smallest, tree.Largest) * 0.8f, 0.3f);
                }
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
                if (map.MapObjects.Any(bridge => bridge.DistanceTo(OnMap(at)) < 1.6f * ScaleFactor) || _crags?.Covers(at) == true) continue;
                var scale = Range(0.25f, 0.75f);
                Add(_random.NextSingle() < 0.5f ? "boulder_round" : "boulder_low", at, scale, 0.25f + scale * 0.2f);
                if (_random.NextSingle() < 0.4f) Add("rubble_scatter", at + Offset(0.8f), Range(0.3f, 0.6f), 0.15f);
                // Rushes stand in groups with open bank between them.
                if (_random.NextSingle() < 0.45f) continue;
                for (var i = _random.Next(2, 7); i > 0; i--)
                    Add("tussock_rush_clump", at + Offset(Range(0.3f, 1.3f)), Range(0.9f, 1.7f), 0.1f);
            }
        }
    }

    // In groups over the shallows, clear of the bridges and the rocks.
    private void Lilies(MapDefinition map, MapPolygon lake)
    {
        foreach (var (start, end) in lake.Edges)
        {
            if (_random.NextSingle() >= _flora.LilyPads) continue;
            var middle = Meters(start).Lerp(Meters(end), Range(0, 1)) + Offset(Range(1.5f, 3.5f));
            for (var i = _random.Next(2, 6); i > 0; i--)
            {
                var at = middle + Offset(Range(0, 2));
                if (!lake.Contains(OnMap(at)) || lake.DistanceToEdge(OnMap(at)) < 1.3f * ScaleFactor || _crags?.Covers(at, 1) == true ||
                    map.MapObjects.Any(bridge => bridge.DistanceTo(OnMap(at)) < 2 * ScaleFactor)) continue;
                Place("lily_pads", at, Range(0.75f, 1.25f), MissionLand.WaterLevel);
            }
        }
    }

    // Low enough to walk over. The Extractor covers the middle.
    private void Stones(Vector2 well)
    {
        for (var i = 0; i < 26; i++)
        {
            var at = well + Offset(Range(2.1f, 3.9f));
            var scale = Range(0.1f, 0.24f);
            Add(_random.NextSingle() < 0.6f ? "boulder_round" : "boulder_low", at, scale, scale * 0.3f);
            if (_random.NextSingle() < 0.3f) Add("rubble_scatter", at + Offset(0.4f), Range(0.25f, 0.5f), 0.04f);
        }
    }

    // Rocks hold the bank beside a bridge.
    private void Corners(MapDefinition map, MapObjectDefinition bridge)
    {
        var (middle, half) = (Meters(bridge.Center), Meters(bridge.Size) / 2);
        foreach (var corner in new[] { new Vector2(-1, -1), new Vector2(1, -1), new Vector2(-1, 1), new Vector2(1, 1) })
            for (var i = 0; i < 5; i++)
            {
                var (inward, scale) = (Range(-0.5f, 2.4f), Range(0.28f, 0.6f));
                // Along the longer side, next to the road and never on it.
                var at = half.X >= half.Y
                    ? middle + corner * new Vector2(half.X - inward, half.Y + 0.35f + scale)
                    : middle + corner * new Vector2(half.X + 0.35f + scale, half.Y - inward);
                if (!map.TerrainRegions.Any(lake => LandMesh.IsWater(lake) && lake.Contains(OnMap(at), 0.7f * ScaleFactor))) continue;
                Add(_random.NextSingle() < 0.5f ? "boulder_round" : "boulder_low", at, scale, 0.2f + scale * 0.2f);
            }
    }

    // Keep ordinary editor shading for untagged shapes, including newly drawn obstacles.
    internal static bool IsCore(MapRegionDefinition region) =>
        region.Shape == "circle" && region.BlocksMovement && region.BlocksBuilding &&
        (region.Tags.Contains("forest") || region.Tags.Contains("rocks"));

    private void Grove(Vector2 center, float radius)
    {
        var main = _random.Next(_flora.Trees.Length);
        for (var i = 0; i < radius * radius * 2; i++)
        {
            var point = i == 0 ? center : center + Offset(Mathf.Sqrt(_random.NextSingle()) * (radius - _flora.Margin));
            if (_trunks.Any(p => p.DistanceTo(point) < _flora.Spacing) || _crags?.Covers(point) == true) continue;
            _trunks.Add(point);
            var species = _flora.Trees[_random.NextSingle() < 0.55f ? main : _random.Next(_flora.Trees.Length)];
            Add(species.Model, point, Range(species.Smallest, species.Largest));
        }
        for (var i = 0f; i < radius * radius * Mathf.Pi * _flora.DeadWood; i++)
        {
            // Near the edge, where the crowns don't hide it.
            var at = center + Offset(radius * Range(0.6f, 0.85f));
            if (_crags?.Covers(at, 0.8f) == true || _trunks.Any(p => p.DistanceTo(at) < 0.8f)) continue;
            Add(_random.NextSingle() < 0.55f ? "fallen_log" : "tree_stump", at, Range(0.75f, 1.1f), 0.03f);
        }
        // Shrubs fill the shoulder. Trunks stay back from passing vehicles.
        for (var i = 0; i < radius * _flora.Shrubs; i++)
            Add("shrub_clump", center + Offset(radius * Range(0.48f, 0.96f)), Range(0.65f, 1.4f));
        for (var i = 0; i < radius * _flora.Ferns; i++)
            Add("fern_clump", center + Offset(radius * Range(0.3f, 1.08f)), Range(0.7f, 1.3f));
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

    // CliffRocks piles up the blocks. This is what lies at their feet and grows between them.
    private void Crag(Vector2 center, float radius)
    {
        for (var i = 0; i < radius * 4; i++)
        {
            var at = center + Offset(radius * Range(0.78f, 0.98f));
            if (_crags!.Covers(at, -0.35f)) continue; // Another circle of the same crag.
            var scale = Range(0.2f, 0.45f);
            Add(_random.NextSingle() < 0.5f ? "boulder_round" : "boulder_low", at, scale, _crags.Rise(at) + scale * 0.25f);
            if (_random.NextSingle() < 0.4f) Add("rubble_scatter", at + Offset(0.4f), Range(0.35f, 0.7f), _crags.Rise(at) + 0.05f);
        }
        for (var i = 0; i < radius * 1.2f; i++) Add("shrub_clump", center + Offset(radius * Range(0.5f, 0.95f)), Range(0.4f, 0.75f), 0.2f);
        if (_random.NextSingle() < 0.6f) return;
        var tree = _flora.Trees[_random.Next(_flora.Trees.Length)];
        Add(tree.Model, center + Offset(radius * Range(0.1f, 0.4f)), Mathf.Min(0.42f + radius * 0.06f, tree.Largest), 0.4f);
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
