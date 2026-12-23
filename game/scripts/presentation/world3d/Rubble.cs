using Godot;
using Stratezone.Simulation;

namespace Stratezone.Presentation.World3D;

/// <summary>
/// Heaps of broken pieces in the outline of the building that stood there. A heap is one mesh, and every kind of
/// building has a few of them. The pieces come from tools/art/build_rubble.py and stay below a soldier's knee.
/// </summary>
internal sealed class Rubble
{
    private const int Variants = 3;
    // The free middle of a destroyed Extractor, where the well is.
    private const float WellMeters = 1.2f;
    // How often each piece turns up, and how much room it takes in meters.
    private static readonly (string Name, float Share, float Room)[] Kinds =
        [("panel", 0.32f, 0.75f), ("slab", 0.14f, 0.8f), ("girder", 0.14f, 0.8f), ("pipes", 0.12f, 0.6f), ("chunk", 0.28f, 0.4f)];
    private readonly Dictionary<(string, int), ArrayMesh?> _heaps = [];
    private readonly Dictionary<bool, StandardMaterial3D> _materials = [];
    private Mesh[]? _pieces;

    /// <summary>Null when the models are missing.</summary>
    public MeshInstance3D? Heap(BuildingState building)
    {
        var key = (building.Definition.Id, building.EntityId % Variants);
        if (!_heaps.TryGetValue(key, out var heap)) _heaps[key] = heap = Build(building, key.Item2);
        if (heap == null) return null;
        var enemy = building.FactionId == ContentIds.Factions.PrivateMilitary;
        if (!_materials.TryGetValue(enemy, out var material))
            _materials[enemy] = material = new StandardMaterial3D
            {
                VertexColorUseAsAlbedo = true, Roughness = 0.9f, AlbedoColor = new Color(enemy ? "ffb9ae" : "ffffff")
            };
        return new MeshInstance3D { Name = $"Rubble_{building.EntityId}", Mesh = heap, MaterialOverride = material };
    }

    private ArrayMesh? Build(BuildingState building, int variant)
    {
        _pieces ??= Kinds.Select(kind => Piece(kind.Name)).OfType<Mesh>().ToArray();
        if (_pieces.Length < Kinds.Length) return null;
        var random = new Random(building.Definition.Id.Length * 31 + variant);
        float Between(float low, float high) => low + (high - low) * random.NextSingle();
        var reach = building.Footprint.BoundingRadius / RtsSimulation.ContentUnitScale;
        var hollow = building.ResourceWellId == null ? 0 : WellMeters;
        var laid = new List<(Vector2 At, float Room)>();
        var tool = new SurfaceTool();
        tool.Begin(Mesh.PrimitiveType.Triangles);
        for (var tries = (int)(reach * reach * 22) + 30; tries > 0; tries--)
        {
            var at = new Vector2(Between(-reach, reach), Between(-reach, reach));
            var roll = random.NextSingle();
            var pick = 0;
            while (pick < Kinds.Length - 1 && (roll -= Kinds[pick].Share) > 0) pick++;
            var room = Kinds[pick].Room;
            if (at.Length() < hollow + room * 0.5f || laid.Any(other => other.At.DistanceTo(at) < (other.Room + room) * 0.52f) ||
                !building.Footprint.Contains(new SimVector2(
                    building.Position.X + at.X * RtsSimulation.ContentUnitScale, building.Position.Y + at.Y * RtsSimulation.ContentUnitScale))) continue;
            laid.Add((at, room));
            var turned = Basis.FromEuler(new Vector3(Between(-0.07f, 0.07f), Between(0, Mathf.Tau), Between(-0.07f, 0.07f)));
            tool.AppendFrom(_pieces[pick], 0, new Transform3D(turned.Scaled(Vector3.One * Between(0.8f, 1.12f)), new Vector3(at.X, 0, at.Y)));
        }
        return tool.Commit();
    }

    private static Mesh? Piece(string name)
    {
        var glb = $"res://assets/models/props/rubble/rubble_{name}.glb";
        var root = MissionUnitLayer.LoadModel(glb, glb)?.Instantiate();
        var mesh = (root as MeshInstance3D ?? root?.FindChildren("*", "MeshInstance3D", true, false).OfType<MeshInstance3D>().First())?.Mesh;
        root?.Free();
        return mesh;
    }
}
