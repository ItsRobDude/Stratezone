using System.Runtime.InteropServices;
using Godot;
using static Stratezone.Presentation.World3D.TerrainRayScene;

namespace Stratezone.Presentation.World3D;

/// <summary>Only visible models from the presentation layer enter this scene. Hidden enemies cannot reflect or shade.</summary>
internal sealed class ActorRayScene
{
    internal sealed record Frame(Geometry Models, List<Placement> Instances);
    private readonly RayMeshes _meshes = new();
    private List<Placement> _visible = [];
    private readonly int _infantry;
    private Frame? _last;

    internal ActorRayScene()
    {
        // A single inexpensive body for secondary rays. The actual animated silhouettes receive the light.
        using var body = new SurfaceTool();
        body.Begin(Mesh.PrimitiveType.Triangles);
        using var sphere = new SphereMesh { RadialSegments = 8, Rings = 4, Radius = 1, Height = 2 };
        void Part(Vector3 center, Vector3 size) =>
            body.AppendFrom(sphere, 0, new Transform3D(Basis.FromScale(size), center));
        Part(new(0, 1.23f, 0), new(.33f, .48f, .24f));
        Part(new(0, 1.78f, 0), new(.2f, .23f, .21f));
        Part(new(.15f, .5f, 0), new(.13f, .51f, .15f));
        Part(new(-.15f, .5f, 0), new(.13f, .51f, .15f));
        using var mesh = body.Commit();
        _infantry = _meshes.AddShape(mesh, paint: new Color(.21f, .19f, .11f));
    }

    internal void Soldier(Transform3D transform, float height, bool enemy)
    {
        transform.Basis *= Basis.FromScale(new(1, height / MissionUnitModel.StandingChest, 1));
        _visible.Add(new(_infantry, transform, 4, enemy));
    }

    internal void Rigid(GeometryInstance3D model, bool enemy, bool vehicle)
    {
        if (!model.Visible) return;
        var at = model.GlobalTransform;
        if (model is MeshInstance3D { Mesh: { } mesh })
        {
            var shape = _meshes.AddShape(mesh, paint: vehicle ? new Color(.27f, .21f, .12f) : null);
            _visible.Add(new(shape, at, 2, enemy));
        }
        else if (model is MultiMeshInstance3D wheels)
        {
            var batch = wheels.Multimesh;
            var wheel = _meshes.AddShape(batch.Mesh, paint: new Color(.04f, .04f, .04f));
            for (int i = 0; i < batch.InstanceCount; i++)
                _visible.Add(new(wheel, at * batch.GetInstanceTransform(i), 2, enemy));
        }
    }

    internal bool PublishChanges(MissionUnitLayer units, TerrainRayEffect effect)
    {
        _visible.Clear();
        units.CollectRayModels(this);
        if (_last != null && CollectionsMarshal.AsSpan(_visible).SequenceEqual(CollectionsMarshal.AsSpan(_last.Instances)))
            return false;
        var models = _last?.Models;
        if (models?.Shapes.Length != _meshes.Count) models = _meshes.Snapshot();
        _last = new Frame(models, _visible);
        // Swap ownership with the renderer. The published list stays immutable until it comes back.
        _visible = effect.Publish(_last) ?? [];
        return true;
    }
}
