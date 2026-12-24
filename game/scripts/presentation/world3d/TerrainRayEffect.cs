using System.Runtime.InteropServices;
using Godot;
using RD = Godot.RenderingDevice;
using Instances = Godot.Collections.Array<Godot.RDAccelerationStructureInstance>;

namespace Stratezone.Presentation.World3D;

/// <summary>Hardware diffuse rays on the cached terrain camera only. All device operations run on the render thread.</summary>
internal sealed partial class TerrainRayEffect : CompositorEffect
{
    internal static bool Supported => RenderingServer.GetCurrentRenderingMethod() == "forward_plus" &&
        RenderingServer.GetRenderingDevice() is { } device && device.HasFeature(RD.Features.RaytracingPipeline);

    private readonly Stack<Rid> _owned = [];
    private Rid _rays, _trace, _resolve, _compute, _table, _sampler, _vertices, _scene, _samples;
    private Rid _frame;
    private readonly List<Rid> _meshes = [];
    private long _entry;
    private Vector2I _size;
    private TerrainRayScene.Shape[] _shapes = [];
    private List<Vector4> _data = [];
    private TerrainRayScene.Placement[]? _pending;
    private Vector4 _sun, _sunlight;
    private volatile bool _released;
    internal volatile bool Failed;
    private int _dispatches;
    internal int Dispatches => Volatile.Read(ref _dispatches);

    internal void Prepare(TerrainRayScene scene, MissionDaylight.Profile profile)
    {
        EffectCallbackType = EffectCallbackTypeEnum.PostTransparent;
        AccessResolvedColor = AccessResolvedDepth = NeedsNormalRoughness = true;
        var sun = -profile.SunDirection.Normalized();
        _sun = new(sun.X, sun.Y, sun.Z, 0);
        var color = profile.Sun.SrgbToLinear() * profile.Energy;
        _sunlight = new(color.R, color.G, color.B, 0);
        _shapes = scene.Shapes.ToArray();
        _data = scene.TakeVertices();
        _pending = scene.Visible();
    }

    internal void Refresh(TerrainRayScene scene) => Interlocked.Exchange(ref _pending, scene.Visible());

    private Rid Own(Rid rid)
    {
        if (!rid.IsValid) throw new InvalidOperationException("Could not allocate a ray tracing resource.");
        _owned.Push(rid);
        return rid;
    }

    private Rid Compile(RD device, RDShaderSource source)
    {
        using var spirv = device.ShaderCompileSpirVFromSource(source);
        var error = spirv.CompileErrorRaygen + spirv.CompileErrorClosestHit + spirv.CompileErrorMiss + spirv.CompileErrorCompute;
        if (error.Length > 0) throw new InvalidOperationException(error);
        return Own(device.ShaderCreateFromSpirV(spirv));
    }

    private void CreatePipelines(RD device)
    {
        using var stages = new RDShaderSource
        {
            SourceRaygen = TerrainRayShaders.Generate, SourceClosestHit = TerrainRayShaders.Hit, SourceMiss = TerrainRayShaders.Miss
        };
        _rays = Compile(device, stages);
        using var shader = new RDPipelineShader { Shader = _rays };
        using var hit = new RDHitGroup { ClosestHitShader = shader };
        _trace = Own(device.RaytracingPipelineCreate([shader], [shader], [hit], 1));
        _table = Own(device.HitSbtCreate(_trace, 1));
        _entry = device.HitSbtRangeAlloc(_table, 1);
        device.HitSbtRangeUpdate(_table, _entry, 0, new[] { 0 });
        using var filter = new RDShaderSource { SourceCompute = TerrainRayShaders.Resolve };
        _resolve = Compile(device, filter);
        _compute = Own(device.ComputePipelineCreate(_resolve));
        using var sampler = new RDSamplerState();
        _sampler = Own(device.SamplerCreate(sampler));
    }

    private void BuildMeshes(RD device)
    {
        const RD.BufferCreationBits flags = RD.BufferCreationBits.DeviceAddressBit |
            RD.BufferCreationBits.AccelerationStructureBuildInputReadOnlyBit | RD.BufferCreationBits.AsStorageBit;
        var vertices = MemoryMarshal.AsBytes(CollectionsMarshal.AsSpan(_data));
        _vertices = Own(device.VertexBufferCreate((uint)vertices.Length, vertices, flags));
        _data = [];
        foreach (var shape in _shapes)
        {
            using var geometry = new RDAccelerationStructureGeometry
            {
                VertexBuffer = _vertices, VertexOffset = (uint)shape.Start * 16, VertexStride = 16,
                VertexCount = (uint)shape.Count, VertexFormat = RD.DataFormat.R32G32B32Sfloat,
                Flags = RD.AccelerationStructureGeometryFlagBits.OpaqueBit
            };
            var blas = Own(device.BlasCreate([geometry], RD.AccelerationStructureFlagBits.PreferFastTraceBit));
            device.BlasBuild(blas);
            _meshes.Add(blas);
        }
    }

    private void PlaceMeshes(RD device, TerrainRayScene.Placement[] placements)
    {
        var instances = new Instances();
        foreach (var (index, transform) in placements)
        {
            instances.Add(new RDAccelerationStructureInstance
            {
                Blas = _meshes[index], Transform = transform, Id = (uint)_shapes[index].Start,
                Mask = 255, HitSbtRange = _entry
            });
        }
        if (_scene.IsValid) device.FreeRid(_scene);
        _scene = device.TlasCreate((uint)instances.Count, RD.AccelerationStructureFlagBits.PreferFastTraceBit);
        if (!_scene.IsValid) throw new InvalidOperationException("Could not allocate a terrain acceleration structure.");
        device.TlasBuild(_scene, instances);
        foreach (var instance in instances) instance.Dispose();
    }

    public override void _RenderCallback(int effectCallbackType, RenderData renderData)
    {
        if (_released || Failed) return;
        try
        {
            var device = RenderingServer.GetRenderingDevice();
            if (!_trace.IsValid)
            {
                CreatePipelines(device);
                BuildMeshes(device);
            }
            if (Interlocked.Exchange(ref _pending, null) is { } placements) PlaceMeshes(device, placements);
            // Release the managed reference before the viewport can be destroyed. If its last owner
            // were the GC finalizer, Godot would try to free the viewport textures off the render thread.
            using var buffers = (RenderSceneBuffersRD)renderData.GetRenderSceneBuffers();
            Draw(device, buffers, renderData.GetRenderSceneData());
            Interlocked.Increment(ref _dispatches);
        }
        catch (Exception error)
        {
            Failed = true;
            GD.PushWarning($"Ultra lighting unavailable. Using High. {error}");
        }
    }

    private static RDUniform Bind(int binding, RD.UniformType type, Rid rid, Rid texture = default)
    {
        var uniform = new RDUniform { Binding = binding, UniformType = type };
        uniform.AddId(rid);
        if (texture.IsValid) uniform.AddId(texture);
        return uniform;
    }

    private void Draw(RD device, RenderSceneBuffersRD buffers, RenderSceneData camera)
    {
        var size = buffers.GetInternalSize();
        if (_size != size)
        {
            _size = size;
            if (_samples.IsValid) device.FreeRid(_samples);
            _samples = device.StorageBufferCreate((uint)(size.X * size.Y * 4));
            if (!_samples.IsValid) throw new InvalidOperationException("Could not allocate the lighting buffer.");
        }

        var view = camera.GetCamTransform();
        // RenderSceneData already has the renderer's Y flip and reversed Z.
        var inverse = camera.GetCamProjection().Inverse();
        static Vector4 Axis(Vector3 axis, float extent) => new(axis.X, axis.Y, axis.Z, extent);
        ReadOnlySpan<Vector4> frame = [
            Axis(view.Basis.X, inverse.X.X), Axis(view.Basis.Y, inverse.Y.Y), Axis(view.Basis.Z, inverse.Z.Z),
            Axis(view.Origin, inverse.W.Z), _sun, _sunlight
        ];
        var constants = MemoryMarshal.AsBytes(frame);
        // Raygen received zeroes with push constants on 4.7.2. Share a uniform buffer with the resolve pass.
        if (!_frame.IsValid) _frame = Own(device.UniformBufferCreate((uint)constants.Length, constants));
        else device.BufferUpdate(_frame, 0, (uint)constants.Length, constants);
        using var parameters = Bind(5, RD.UniformType.UniformBuffer, _frame);
        using var depth = Bind(0, RD.UniformType.SamplerWithTexture, _sampler, buffers.GetDepthLayer(0, false));
        using var normal = Bind(1, RD.UniformType.SamplerWithTexture, _sampler, buffers.GetTexture("forward_clustered", "normal_roughness"));
        using var light = Bind(2, RD.UniformType.StorageBuffer, _samples);
        using var scene = Bind(3, RD.UniformType.AccelerationStructure, _scene);
        using var geometry = Bind(4, RD.UniformType.StorageBuffer, _vertices);
        using var color = Bind(3, RD.UniformType.Image, buffers.GetColorLayer(0, false));
        var traceSet = UniformSetCacheRD.GetCache(_rays, 0, [depth, normal, light, scene, geometry, parameters]);
        var filterSet = UniformSetCacheRD.GetCache(_resolve, 0, [depth, normal, light, color, parameters]);
        if (!traceSet.IsValid || !filterSet.IsValid) throw new InvalidOperationException("Terrain buffers are unavailable.");

        long rays = device.RaytracingListBegin();
        device.RaytracingListBindRaytracingPipeline(rays, _trace);
        device.RaytracingListBindUniformSet(rays, traceSet, 0);
        device.RaytracingListTraceRays(rays, 0, _table, (uint)size.X, (uint)size.Y, 1);
        device.RaytracingListEnd();

        long filter = device.ComputeListBegin();
        device.ComputeListBindComputePipeline(filter, _compute);
        device.ComputeListBindUniformSet(filter, filterSet, 0);
        device.ComputeListDispatch(filter, (uint)(size.X + 7) / 8, (uint)(size.Y + 7) / 8, 1);
        device.ComputeListEnd();
    }

    internal void Release()
    {
        _released = true;
        RenderingServer.CallOnRenderThread(Callable.From(() =>
        {
            var device = RenderingServer.GetRenderingDevice();
            if (_samples.IsValid) device.FreeRid(_samples);
            if (_scene.IsValid) device.FreeRid(_scene);
            while (_owned.TryPop(out var rid)) device.FreeRid(rid);
        }));
    }
}
