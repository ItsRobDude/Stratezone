using System.Runtime.InteropServices;
using Godot;
using RD = Godot.RenderingDevice;

namespace Stratezone.Presentation.World3D;

/// <summary>Shared GPU pipeline for the three mission cameras. All device operations run on the render thread.</summary>
internal sealed partial class TerrainRayEffect : CompositorEffect
{
    internal static bool Supported => RenderingServer.GetCurrentRenderingMethod() == "forward_plus" &&
        RenderingServer.GetRenderingDevice() is { } device && device.HasFeature(RD.Features.RaytracingPipeline);

    private RayPipelines _pipeline = null!;
    private Rid _samples, _work;
    private readonly CameraBindings[] _frames = [new(), new(), new()];
    private readonly RayWorld _world = new();
    private Vector2I _size;
    private Transform3D _terrainOrigin;
    private Projection _terrainProjection;
    private Vector2I _terrainOffset;
    private int _terrainVersion = -1;
    private Vector4 _sun, _sunlight;
    private volatile bool _released;
    internal volatile bool Failed;
    private readonly int[] _dispatches = new int[3];
    internal int Dispatches => Volatile.Read(ref _dispatches[0]);
    internal int ModelDispatches => Volatile.Read(ref _dispatches[1]);
    internal int LakeDispatches => Volatile.Read(ref _dispatches[2]);
    internal int TerrainBuilds => _world.TerrainBuilds;
    internal int ModelBuilds => _world.ModelBuilds;

    internal Compositor CameraPass(RayCameraPass.View view) => new()
    {
        CompositorEffects = [new RayCameraPass(this, view)]
    };

    internal void Prepare(TerrainRayScene scene, MissionDaylight.Profile profile, RayPipelines pipeline)
    {
        _pipeline = pipeline;
        EffectCallbackType = EffectCallbackTypeEnum.PostTransparent;
        AccessResolvedColor = AccessResolvedDepth = NeedsNormalRoughness = true;
        var sun = -profile.SunDirection.Normalized();
        _sun = new(sun.X, sun.Y, sun.Z, 0);
        var color = profile.Sun.SrgbToLinear() * profile.Energy;
        _sunlight = new(color.R, color.G, color.B, 0);
        _world.Prepare(scene);
    }

    internal void Refresh(TerrainRayScene scene) => _world.Refresh(scene);
    internal List<TerrainRayScene.Placement>? Publish(ActorRayScene.Frame actors) => _world.Publish(actors);

    public override void _RenderCallback(int effectCallbackType, RenderData renderData) =>
        Render(RayCameraPass.View.Terrain, renderData);

    internal void Render(RayCameraPass.View pass, RenderData renderData)
    {
        if (_released || Failed) return;
        try
        {
            var device = RenderingServer.GetRenderingDevice();
            _pipeline.EnsureReady(device);
            _world.Update(device, _pipeline.Entry);
            // Release the managed reference before the viewport can be destroyed. If its last owner
            // were the GC finalizer, Godot would try to free the viewport textures off the render thread.
            using var buffers = (RenderSceneBuffersRD)renderData.GetRenderSceneBuffers();
            Draw(device, buffers, renderData.GetRenderSceneData(), pass);
            Interlocked.Increment(ref _dispatches[(int)pass]);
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

    // An orthographic pan translates all static surfaces by the same number of pixels, at any height.
    // Measure from a fixed origin so repeated subpixel moves cannot accumulate rounding error.
    private Vector4 TerrainScroll(Transform3D view, Projection inverse)
    {
        if (_terrainVersion != _world.TerrainBuilds || _terrainProjection != inverse || _terrainOrigin.Basis != view.Basis)
        {
            _terrainOrigin = view;
            _terrainProjection = inverse;
            _terrainVersion = _world.TerrainBuilds;
            _terrainOffset = default;
            return new(0, 0, _size.X, _size.Y); // No overlap after a cut, zoom or geometry change.
        }
        Vector3 travel = view.Origin - _terrainOrigin.Origin;
        var offset = new Vector2I(
            Mathf.RoundToInt(travel.Dot(view.Basis.X) * _size.X / (2 * inverse.X.X)),
            Mathf.RoundToInt(travel.Dot(view.Basis.Y) * _size.Y / (2 * inverse.Y.Y)));
        var delta = offset - _terrainOffset;
        _terrainOffset = offset;
        return new(Mathf.PosMod(offset.X, _size.X), Mathf.PosMod(offset.Y, _size.Y), delta.X, delta.Y);
    }

    private void Draw(RD device, RenderSceneBuffersRD buffers, RenderSceneData camera, RayCameraPass.View pass)
    {
        var size = buffers.GetInternalSize();
        bool lake = pass == RayCameraPass.View.Lake;
        bool terrain = pass == RayCameraPass.View.Terrain;
        if (!lake && _size != size)
        {
            _size = size;
            if (_samples.IsValid) device.FreeRid(_samples);
            if (_work.IsValid) device.FreeRid(_work);
            _terrainVersion = -1;
            // One current sample per pixel, followed by the terrain's light, depth and normal.
            _samples = device.StorageBufferCreate((uint)(size.X * size.Y * 16));
            _work = device.StorageBufferCreate((uint)(size.X * size.Y + 1) * 4);
            if (!_samples.IsValid || !_work.IsValid) throw new InvalidOperationException("Could not allocate the lighting buffers.");
        }

        var view = camera.GetCamTransform();
        // RenderSceneData already has the renderer's Y flip and reversed Z.
        var inverse = camera.GetCamProjection().Inverse();
        static Vector4 Axis(Vector3 axis, float extent) => new(axis.X, axis.Y, axis.Z, extent);
        ReadOnlySpan<Vector4> frame = [
            Axis(view.Basis.X, inverse.X.X), Axis(view.Basis.Y, inverse.Y.Y), Axis(view.Basis.Z, inverse.Z.Z),
            Axis(view.Origin, inverse.W.Z), _sun with { W = (int)pass }, _sunlight with { W = MissionLand.WaterLevel },
            terrain ? TerrainScroll(view, inverse) : default
        ];
        var cache = _frames[(int)pass];
        cache.UpdateParameters(device, frame);
        var inputs = new Inputs(buffers.GetDepthLayer(0, false),
            buffers.GetTexture("forward_clustered", "normal_roughness"), buffers.GetColorLayer(0, false),
            lake ? _pipeline.Unused : _samples, _world.TerrainScene, _world.ModelScene,
            _world.TerrainVertices, _world.ModelVertices, terrain ? _work : _pipeline.Unused);
        if (cache.Inputs != inputs || !device.UniformSetIsValid(cache.Trace) ||
            (!lake && !device.UniformSetIsValid(cache.Resolve)) || (terrain && !device.UniformSetIsValid(cache.Gather)))
            BindCamera(cache, inputs, lake, terrain);

        if (terrain)
        {
            if (device.BufferClear(_work, 0, 4) != Error.Ok) throw new InvalidOperationException("Could not clear the ray count.");
            Compute(device, _pipeline.Collect, cache.Gather, size);
        }
        long rays = device.RaytracingListBegin();
        device.RaytracingListBindRaytracingPipeline(rays, _pipeline.Trace);
        device.RaytracingListBindUniformSet(rays, cache.Trace, 0);
        // Pad the terrain launch to whole tiles. The shader tests the queue length before reading.
        uint width = (uint)(terrain ? (size.X + 7) & ~7 : size.X);
        uint height = (uint)(terrain ? (size.Y + 7) & ~7 : size.Y);
        device.RaytracingListTraceRays(rays, 0, _pipeline.Table, width, height, 1);
        device.RaytracingListEnd();
        if (!lake) Compute(device, _pipeline.Compute, cache.Resolve, size);
    }

    private static void Compute(RD device, Rid pipeline, Rid bindings, Vector2I size)
    {
        long filter = device.ComputeListBegin();
        device.ComputeListBindComputePipeline(filter, pipeline);
        device.ComputeListBindUniformSet(filter, bindings, 0);
        device.ComputeListDispatch(filter, (uint)(size.X + 7) / 8, (uint)(size.Y + 7) / 8, 1);
        device.ComputeListEnd();
    }

    private readonly record struct Inputs(Rid Depth, Rid Normals, Rid Color, Rid Light, Rid Terrain,
        Rid Actors, Rid Geometry, Rid Models, Rid Work);

    // Godot caches the sets themselves. Keeping their handles avoids constructing and marshaling
    // RDUniform objects every frame. Check all inputs again after resizes and scene changes.
    private sealed class CameraBindings
    {
        private readonly Vector4[] _values = new Vector4[7];
        internal Rid Parameters, Gather, Trace, Resolve;
        internal Inputs Inputs;

        internal void UpdateParameters(RD device, ReadOnlySpan<Vector4> frame)
        {
            if (Parameters.IsValid && frame.SequenceEqual(_values)) return;
            // Raygen received zeroes with push constants on 4.7.2. Share a uniform buffer with the resolve pass.
            var bytes = MemoryMarshal.AsBytes(frame);
            if (!Parameters.IsValid)
            {
                Parameters = device.UniformBufferCreate((uint)bytes.Length, bytes);
                if (!Parameters.IsValid) throw new InvalidOperationException("Could not allocate the camera parameters.");
            }
            else if (device.BufferUpdate(Parameters, 0, (uint)bytes.Length, bytes) != Error.Ok)
                throw new InvalidOperationException("Could not update the camera parameters.");
            frame.CopyTo(_values);
        }
    }

    private void BindCamera(CameraBindings cache, Inputs inputs, bool lake, bool terrain)
    {
        using var parameters = Bind(5, RD.UniformType.UniformBuffer, cache.Parameters);
        using var depth = Bind(0, RD.UniformType.SamplerWithTexture, _pipeline.Sampler, inputs.Depth);
        using var normal = Bind(1, RD.UniformType.SamplerWithTexture, _pipeline.Sampler, inputs.Normals);
        using var light = Bind(2, RD.UniformType.StorageBuffer, inputs.Light);
        using var scene = Bind(3, RD.UniformType.AccelerationStructure, inputs.Terrain);
        using var actors = Bind(8, RD.UniformType.AccelerationStructure, inputs.Actors);
        using var geometry = Bind(4, RD.UniformType.StorageBuffer, inputs.Geometry);
        using var models = Bind(6, RD.UniformType.StorageBuffer, inputs.Models);
        using var target = Bind(7, RD.UniformType.Image, inputs.Color);
        using var color = Bind(3, RD.UniformType.Image, inputs.Color);
        using var work = Bind(9, RD.UniformType.StorageBuffer, inputs.Work);
        var traceSet = UniformSetCacheRD.GetCache(_pipeline.Rays, 0, [depth, normal, light, scene, geometry, parameters, models, target, actors, work]);
        var gatherSet = terrain ? UniformSetCacheRD.GetCache(_pipeline.Gather, 0, [depth, normal, light, color, parameters, work]) : default;
        var filterSet = lake ? default : UniformSetCacheRD.GetCache(_pipeline.Resolve, 0, [depth, normal, light, color, parameters]);
        if (!traceSet.IsValid || (!lake && !filterSet.IsValid) || (terrain && !gatherSet.IsValid))
            throw new InvalidOperationException("Terrain buffers are unavailable.");
        cache.Inputs = inputs;
        cache.Gather = gatherSet;
        cache.Trace = traceSet;
        cache.Resolve = filterSet;
    }

    internal void Release()
    {
        _released = true;
        RenderingServer.CallOnRenderThread(Callable.From(() =>
        {
            var device = RenderingServer.GetRenderingDevice();
            if (_samples.IsValid) device.FreeRid(_samples);
            if (_work.IsValid) device.FreeRid(_work);
            _world.Release(device);
            foreach (var frame in _frames) if (frame.Parameters.IsValid) device.FreeRid(frame.Parameters);
        }));
    }
}

/// <summary>The unit layer survives mission loads. Keep only immutable device resources for its lifetime.</summary>
internal sealed class RayPipelines
{
    private readonly Stack<Rid> _owned = [];
    internal Rid Rays, Trace, Gather, Collect, Resolve, Compute, Table, Sampler, Unused;
    internal long Entry;
    internal int Builds { get; private set; }

    internal void EnsureReady(RD device)
    {
        if (Trace.IsValid) return;
        try
        {
            CreatePipelines(device);
            Builds++;
        }
        catch
        {
            Free(device);
            throw;
        }
    }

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
        Rays = Compile(device, stages);
        using var shader = new RDPipelineShader { Shader = Rays };
        using var hit = new RDHitGroup { ClosestHitShader = shader };
        Trace = Own(device.RaytracingPipelineCreate([shader], [shader], [hit], 1));
        Table = Own(device.HitSbtCreate(Trace, 1));
        Entry = device.HitSbtRangeAlloc(Table, 1);
        device.HitSbtRangeUpdate(Table, Entry, 0, new[] { 0 });
        using var gather = new RDShaderSource { SourceCompute = TerrainRayShaders.Gather };
        Gather = Compile(device, gather);
        Collect = Own(device.ComputePipelineCreate(Gather));
        using var filter = new RDShaderSource { SourceCompute = TerrainRayShaders.Resolve };
        Resolve = Compile(device, filter);
        Compute = Own(device.ComputePipelineCreate(Resolve));
        using var sampler = new RDSamplerState();
        Sampler = Own(device.SamplerCreate(sampler));
        Unused = Own(device.StorageBufferCreate(4));
    }

    internal void Release() => RenderingServer.CallOnRenderThread(
        Callable.From(() => Free(RenderingServer.GetRenderingDevice())));

    private void Free(RD device)
    {
        while (_owned.TryPop(out var rid)) device.FreeRid(rid);
        Trace = default;
    }
}
