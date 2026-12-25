using Godot;

namespace Stratezone.Presentation.World3D;

/// <summary>Snapshot the terrain world on the scene thread. The render thread only sees value data.</summary>
internal sealed class TerrainRayScene
{
    internal readonly record struct Shape(int Start, int Count);
    internal readonly record struct Placement(int ShapeIndex, Transform3D Transform, byte Mask = 1, bool Enemy = false);
    internal sealed record Geometry(Shape[] Shapes, Vector4[] Vertices);

    private readonly List<(Node3D Owner, Placement Placement)> _placements = [];
    internal readonly RayMeshes Meshes = new();

    internal TerrainRayScene(SubViewport terrain, ShaderMaterial ground, Mesh? spentOre)
    {
        // Stay inside this viewport. The lake camera shares this world, and the actor world is private.
        foreach (var node in terrain.GetChildren().OfType<Node3D>()) Collect(node, ground);
        if (spentOre != null) Meshes.AddShape(spentOre);
    }

    private void Collect(Node3D node, ShaderMaterial ground)
    {
        if (node is MultiMeshInstance3D batch && batch.CastShadow != GeometryInstance3D.ShadowCastingSetting.Off)
        {
            var instances = batch.Multimesh;
            int shape = Meshes.AddShape(instances.Mesh, batch.MaterialOverride);
            var transform = batch.GlobalTransform;
            for (int i = 0; i < instances.InstanceCount; i++)
                _placements.Add((batch, new(shape, transform * instances.GetInstanceTransform(i))));
        }
        else if (node is MeshInstance3D { Mesh: { } mesh } model &&
            (model.MaterialOverride == ground || model.CastShadow != GeometryInstance3D.ShadowCastingSetting.Off))
        {
            int shape = Meshes.AddShape(mesh, model.MaterialOverride, model.MaterialOverride == ground);
            _placements.Add((model, new(shape, model.GlobalTransform)));
        }
        foreach (var child in node.GetChildren().OfType<Node3D>()) Collect(child, ground);
    }

    // Both bridge and well states are resident. Changes only replace the instance list.
    internal Placement[] Visible() => _placements.Where(p => p.Owner.IsVisibleInTree())
        .Select(p => p.Owner is MeshInstance3D model
            ? new Placement(Meshes.IndexOf(model.Mesh), p.Placement.Transform)
            : p.Placement).ToArray();
}

// Keep a single triangle stream per distinct mesh, even in a crowd of identical vehicles.
internal sealed class RayMeshes
{
    private readonly List<Vector4> _vertices = [];
    private readonly List<TerrainRayScene.Shape> _shapes = [];
    private readonly Dictionary<ulong, int> _meshes = [];
    internal int IndexOf(Mesh mesh) => _meshes[mesh.GetInstanceId()];
    internal int Count => _shapes.Count;

    internal TerrainRayScene.Geometry Snapshot(bool release = false)
    {
        var data = new TerrainRayScene.Geometry(_shapes.ToArray(), _vertices.ToArray());
        if (release)
        {
            _vertices.Clear();
            _vertices.TrimExcess();
        }
        return data;
    }

    internal int AddShape(Mesh mesh, Material? material = null, bool ground = false, Color? paint = null)
    {
        if (_meshes.TryGetValue(mesh.GetInstanceId(), out var index)) return index;
        index = _shapes.Count;
        _meshes.Add(mesh.GetInstanceId(), index);
        int start = _vertices.Count;
        // Procedural ground and stone encode masks in COLOR. Use their average linear reflectance for
        // secondary rays. Foliage, ore and painted models carry the actual colors on the mesh.
        Color? diffuse = ground ? new Color(.126f, .157f, .061f)
            : material is ShaderMaterial { Shader.ResourcePath: var path } &&
              (path.EndsWith("/rock.gdshader") || path.EndsWith("/cliff.gdshader")) ? new Color(.17f, .16f, .15f)
            : null;
        for (int i = 0; i < mesh.GetSurfaceCount(); i++)
        {
            using var arrays = mesh.SurfaceGetArrays(i);
            var positions = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var colors = diffuse == null ? arrays[(int)Mesh.ArrayType.Color].AsColorArray() : [];
            var albedo = (mesh.SurfaceGetMaterial(i) as StandardMaterial3D)?.AlbedoColor.SrgbToLinear();
            float tint = (diffuse ?? paint ?? albedo ?? new Color(.18f, .18f, .18f)).ToAbgr32() & 0xffffff;
            var indices = arrays[(int)Mesh.ArrayType.Index].AsInt32Array();
            int count = indices.Length == 0 ? positions.Length : indices.Length;
            _vertices.EnsureCapacity(_vertices.Count + count);
            for (int j = 0; j < count; j++)
            {
                int v = indices.Length == 0 ? j : indices[j];
                var p = positions[v];
                float packed = colors.Length == 0 ? tint : colors[v].ToAbgr32() & 0xffffff;
                _vertices.Add(new Vector4(p.X, p.Y, p.Z, packed));
            }
        }
        _shapes.Add(new TerrainRayScene.Shape(start, _vertices.Count - start));
        return index;
    }
}
