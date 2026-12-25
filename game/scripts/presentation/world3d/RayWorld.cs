using Godot;
using System.Runtime.InteropServices;
using RD = Godot.RenderingDevice;
using Instances = Godot.Collections.Array<Godot.RDAccelerationStructureInstance>;
using static Stratezone.Presentation.World3D.TerrainRayScene;

namespace Stratezone.Presentation.World3D;

/// <summary>Render-thread geometry shared by the terrain, actor and lake cameras.</summary>
internal sealed class RayWorld
{
    private sealed class Layer(RD.AccelerationStructureFlagBits flags)
    {
        internal Rid Buffer;
        private Shape[] _shapes = [];
        private readonly List<Rid> _meshes = [];

        internal void Build(RD device, Geometry data)
        {
            Release(device);
            _shapes = data.Shapes;
            const RD.BufferCreationBits usage = RD.BufferCreationBits.DeviceAddressBit |
                RD.BufferCreationBits.AccelerationStructureBuildInputReadOnlyBit | RD.BufferCreationBits.AsStorageBit;
            var vertices = MemoryMarshal.AsBytes(data.Vertices.AsSpan());
            Buffer = device.VertexBufferCreate((uint)vertices.Length, vertices, usage);
            if (!Buffer.IsValid) throw new InvalidOperationException("Could not allocate the ray geometry.");
            foreach (var shape in _shapes)
            {
                if (shape.Start >= 1 << 22) throw new InvalidOperationException("Ray geometry exceeds the instance index range.");
                using var input = new RDAccelerationStructureGeometry
                {
                    VertexBuffer = Buffer, VertexOffset = (uint)shape.Start * 16, VertexStride = 16,
                    VertexCount = (uint)shape.Count, VertexFormat = RD.DataFormat.R32G32B32Sfloat,
                    Flags = RD.AccelerationStructureGeometryFlagBits.OpaqueBit
                };
                var blas = device.BlasCreate([input], RD.AccelerationStructureFlagBits.PreferFastTraceBit);
                if (!blas.IsValid) throw new InvalidOperationException("Could not build the ray geometry.");
                _meshes.Add(blas);
                if (device.BlasBuild(blas) != Error.Ok) throw new InvalidOperationException("Ray geometry build failed.");
            }
        }

        private readonly Instances _instances = new();
        private readonly List<RDAccelerationStructureInstance> _slots = [];
        private int _capacity;
        internal Rid Scene { get; private set; }
        internal int Builds { get; private set; }

        internal void Place(RD device, ReadOnlySpan<Placement> placements, long entry,
            ReadOnlySpan<Placement> previous = default)
        {
            int count = placements.Length;
            while (_slots.Count > count)
            {
                _slots[^1].Dispose();
                _instances.RemoveAt(_slots.Count - 1);
                _slots.RemoveAt(_slots.Count - 1);
            }
            if (count == 0)
            {
                FreeScene(device);
                return;
            }
            if (count > _capacity)
            {
                FreeScene(device);
                _capacity = count + 64;
                Scene = device.TlasCreate((uint)_capacity, flags);
                if (!Scene.IsValid) throw new InvalidOperationException("Could not allocate the ray scene.");
            }
            for (int i = 0; i < count; i++)
            {
                ref readonly var p = ref placements[i];
                if (i == _slots.Count)
                {
                    var slot = new RDAccelerationStructureInstance { HitSbtRange = entry };
                    _slots.Add(slot);
                    _instances.Add(slot);
                }
                var instance = _slots[i];
                if (i < previous.Length)
                {
                    ref readonly var old = ref previous[i];
                    if (old.ShapeIndex == p.ShapeIndex && old.Mask == p.Mask && old.Enemy == p.Enemy)
                    {
                        if (old.Transform != p.Transform) instance.Transform = p.Transform;
                        continue;
                    }
                }
                instance.Blas = _meshes[p.ShapeIndex];
                instance.Transform = p.Transform;
                instance.Mask = p.Mask;
                // The upper two bits of the 24-bit custom index select the vertex stream and team.
                instance.Id = (uint)_shapes[p.ShapeIndex].Start | (p.Mask == 1 ? 0u : 1u << 23) | (p.Enemy ? 1u << 22 : 0u);
            }
            if (device.TlasBuild(Scene, _instances) != Error.Ok) throw new InvalidOperationException("Ray scene build failed.");
            Builds++;
        }

        private void FreeScene(RD device)
        {
            if (Scene.IsValid) device.FreeRid(Scene);
            Scene = default;
            _capacity = 0;
        }

        internal void Release(RD device)
        {
            FreeScene(device);
            foreach (var instance in _slots) instance.Dispose();
            _slots.Clear();
            _instances.Clear();
            foreach (var mesh in _meshes) device.FreeRid(mesh);
            _meshes.Clear();
            if (Buffer.IsValid) device.FreeRid(Buffer);
            Buffer = default;
        }
    }

    // TlasBuild consumes every instance, including stationary ones. Keep the landscape out of
    // the moving list so it only needs rebuilding when a well or bridge changes.
    private readonly Layer _land = new(RD.AccelerationStructureFlagBits.PreferFastTraceBit);
    private readonly Layer _models = new(RD.AccelerationStructureFlagBits.PreferFastBuildBit);
    private Geometry? _initial;
    private Placement[]? _terrain;
    private ActorRayScene.Frame? _pending;
    private ActorRayScene.Frame? _current;
    private List<Placement>? _spare;
    internal Rid TerrainScene => _land.Scene;
    // An empty model layer binds the land with the disjoint model mask. It can only miss.
    internal Rid ModelScene => _models.Scene.IsValid ? _models.Scene : _land.Scene;
    internal Rid TerrainVertices => _land.Buffer;
    internal Rid ModelVertices => _models.Buffer.IsValid ? _models.Buffer : _land.Buffer;
    internal int TerrainBuilds => _land.Builds;
    internal int ModelBuilds => _models.Builds;

    internal void Prepare(TerrainRayScene scene)
    {
        _initial = scene.Meshes.Snapshot(release: true);
        _terrain = scene.Visible();
    }

    internal void Refresh(TerrainRayScene scene) => Interlocked.Exchange(ref _terrain, scene.Visible());
    // A superseded pending frame was never read. Otherwise reuse a list retired by the render thread.
    internal List<Placement>? Publish(ActorRayScene.Frame actors) =>
        Interlocked.Exchange(ref _pending, actors)?.Instances ?? Interlocked.Exchange(ref _spare, null);

    internal void Update(RD device, long entry)
    {
        if (_initial != null)
        {
            _land.Build(device, _initial);
            _initial = null;
        }
        var terrain = Interlocked.Exchange(ref _terrain, null);
        var actors = Interlocked.Exchange(ref _pending, null);
        if (terrain != null) _land.Place(device, terrain, entry);
        if (actors == null) return;

        var previous = _current?.Instances;
        bool rebuild = actors.Models != _current?.Models;
        if (rebuild) _models.Build(device, actors.Models);
        _models.Place(device, CollectionsMarshal.AsSpan(actors.Instances), entry,
            rebuild ? default : CollectionsMarshal.AsSpan(previous));
        _current = actors;
        if (previous != null) Interlocked.Exchange(ref _spare, previous);
    }

    internal void Release(RD device)
    {
        _models.Release(device);
        _land.Release(device);
    }
}
