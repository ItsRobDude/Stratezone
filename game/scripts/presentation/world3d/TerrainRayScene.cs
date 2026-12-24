using Godot;

namespace Stratezone.Presentation.World3D;

/// <summary>Snapshot the terrain world on the scene thread. The render thread only sees value data.</summary>
internal sealed class TerrainRayScene
{
    internal readonly record struct Shape(int Start, int Count);
    internal readonly record struct Placement(int ShapeIndex, Transform3D Transform);

    private List<Vector4> _vertices = [];
    internal readonly List<Shape> Shapes = [];
    private readonly List<(Node3D Owner, Placement Placement)> _placements = [];
    private readonly Dictionary<ulong, int> _meshes = [];

    internal TerrainRayScene(SubViewport terrain, ShaderMaterial ground, Mesh? spentOre)
    {
        // Stay inside this viewport. The lake camera shares this world, and the actor world is private.
        foreach (var node in terrain.GetChildren().OfType<Node3D>()) Collect(node, ground);
        if (spentOre != null) AddShape(spentOre, null, ground);
    }

    private void Collect(Node3D node, ShaderMaterial ground)
    {
        if (node is MultiMeshInstance3D batch && batch.CastShadow != GeometryInstance3D.ShadowCastingSetting.Off)
        {
            var instances = batch.Multimesh;
            int shape = AddShape(instances.Mesh, batch.MaterialOverride, ground);
            var transform = batch.GlobalTransform;
            for (int i = 0; i < instances.InstanceCount; i++)
                _placements.Add((batch, new(shape, transform * instances.GetInstanceTransform(i))));
        }
        else if (node is MeshInstance3D { Mesh: { } mesh } model &&
            (model.MaterialOverride == ground || model.CastShadow != GeometryInstance3D.ShadowCastingSetting.Off))
        {
            int shape = AddShape(mesh, model.MaterialOverride, ground);
            _placements.Add((model, new(shape, model.GlobalTransform)));
        }
        foreach (var child in node.GetChildren().OfType<Node3D>()) Collect(child, ground);
    }

    // Both bridge and well states are resident. Changes only replace the instance list.
    internal Placement[] Visible() => _placements.Where(p => p.Owner.IsVisibleInTree())
        .Select(p => p.Owner is MeshInstance3D model
            ? new Placement(_meshes[model.Mesh.GetInstanceId()], p.Placement.Transform)
            : p.Placement).ToArray();

    internal List<Vector4> TakeVertices()
    {
        var vertices = _vertices;
        _vertices = [];
        return vertices;
    }

    private int AddShape(Mesh mesh, Material? material, ShaderMaterial ground)
    {
        if (_meshes.TryGetValue(mesh.GetInstanceId(), out var index)) return index;
        index = Shapes.Count;
        _meshes.Add(mesh.GetInstanceId(), index);
        int start = _vertices.Count;
        // Procedural ground and stone encode masks in COLOR. Use their average linear reflectance for
        // secondary rays. Foliage, ore and painted models carry the actual colors on the mesh.
        Color? diffuse = material == ground ? new Color(.126f, .157f, .061f)
            : material is ShaderMaterial { Shader.ResourcePath: var path } &&
              (path.EndsWith("/rock.gdshader") || path.EndsWith("/cliff.gdshader")) ? new Color(.17f, .16f, .15f)
            : null;
        for (int i = 0; i < mesh.GetSurfaceCount(); i++)
        {
            using var arrays = mesh.SurfaceGetArrays(i);
            var positions = arrays[(int)Mesh.ArrayType.Vertex].AsVector3Array();
            var colors = diffuse == null ? arrays[(int)Mesh.ArrayType.Color].AsColorArray() : [];
            float tint = (diffuse ?? new Color(.18f, .18f, .18f)).ToAbgr32() & 0xffffff;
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
        Shapes.Add(new Shape(start, _vertices.Count - start));
        return index;
    }
}
