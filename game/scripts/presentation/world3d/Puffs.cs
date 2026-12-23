using Godot;

namespace Stratezone.Presentation.World3D;

/// <summary>The numbers match puff.gdshader.</summary>
internal enum PuffKind { Smoke, Fire, Dust, Cloud }

/// <summary>
/// All smoke, fire and dust on the map in one draw call. A puff is written once, when it is let go. The shader moves
/// and fades it from then on. Past the limit the oldest is replaced.
/// </summary>
internal sealed partial class Puffs : MultiMeshInstance3D
{
    internal const int Limit = 4096;
    private const int NoiseSize = 128;
    private readonly (PuffKind Kind, float Gone)[] _puffs = new (PuffKind, float)[Limit];
    private readonly ShaderMaterial _material;
    private float _clock;
    private float _lastGone;
    private int _next;

    public Puffs()
    {
        Name = "Puffs";
        CastShadow = ShadowCastingSetting.Off;
        using var noise = new FastNoiseLite { NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Seed = 11, Frequency = 0.03f, FractalOctaves = 4 };
        using var image = noise.GetSeamlessImage(NoiseSize, NoiseSize);
        image.GenerateMipmaps();
        _material = new ShaderMaterial
        {
            // Over the explosions.
            Shader = GD.Load<Shader>("res://scripts/presentation/world3d/puff.gdshader"), RenderPriority = 2
        };
        _material.SetShaderParameter("ragged", ImageTexture.CreateFromImage(image));
        MaterialOverride = _material;
        Multimesh = new MultiMesh
        {
            TransformFormat = MultiMesh.TransformFormatEnum.Transform3D, UseCustomData = true, UseColors = true,
            Mesh = new QuadMesh { Size = Vector2.One * 2 }, InstanceCount = Limit, VisibleInstanceCount = 0
        };
        // They cover the whole map, so skip rebuilding the bounds on every puff.
        CustomAabb = new Aabb(new Vector3(-400, -10, -400), new Vector3(800, 60, 800));
    }

    /// <param name="speed">Meters a second at the start. It runs out.</param>
    /// <param name="size">Half its width in meters, about halfway through its life.</param>
    /// <param name="age">For one that should have been let go earlier.</param>
    public void Add(PuffKind kind, Vector3 at, Vector3 speed, float size, float life, float strength = 1, float age = 0)
    {
        var index = _next;
        _next = (_next + 1) % Limit;
        _puffs[index] = (kind, _clock - age + life);
        _lastGone = Mathf.Max(_lastGone, _clock - age + life);
        Multimesh.SetInstanceTransform(index, new Transform3D(Basis.Identity, at));
        Multimesh.SetInstanceColor(index, new Color(speed.X, speed.Y, speed.Z, strength));
        Multimesh.SetInstanceCustomData(index, new Color(_clock - age, life, (int)kind + GD.Randf() * 0.998f, size));
        Multimesh.VisibleInstanceCount = Mathf.Max(Multimesh.VisibleInstanceCount, index + 1);
    }

    public void Advance(float delta)
    {
        _clock += delta;
        if (_clock >= _lastGone) Clear();
        _material.SetShaderParameter("clock", _clock);
    }

    public void Clear()
    {
        Multimesh.VisibleInstanceCount = 0;
        _clock = _lastGone = _next = 0;
    }

    /// <summary>How many there are at the moment, by the number of the kind. For the checks in tools.</summary>
    public int Count(int kind)
    {
        var count = 0;
        for (var i = 0; i < Multimesh.VisibleInstanceCount; i++)
            if ((int)_puffs[i].Kind == kind && _puffs[i].Gone > _clock) count++;
        return count;
    }
}
