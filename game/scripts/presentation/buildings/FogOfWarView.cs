using Godot;
using Stratezone.Presentation.World3D;
using Stratezone.Simulation;

public partial class FogOfWarView : Node2D
{
    private FogOfWarState? _fog;
    private FogCoverage? _coverage;
    private int _revision = -1;
    private bool _reveal;
    private bool _flat;
    private Rect2 _bounds;
    private readonly ShaderMaterial _clouds = new();

    public override void _Ready()
    {
        _clouds.Shader = GD.Load<Shader>("res://scripts/presentation/buildings/fog_clouds.gdshader");
        using var noise = new FastNoiseLite
        {
            Seed = 42, NoiseType = FastNoiseLite.NoiseTypeEnum.Simplex, Frequency = .035f, FractalOctaves = 5
        };
        using var image = noise.GetSeamlessImage(256, 256);
        image.GenerateMipmaps();
        _clouds.SetShaderParameter("vapor", ImageTexture.CreateFromImage(image));
        Material = _clouds;
    }

    public void UpdateFromState(FogOfWarState fog, Rect2 visibleWorldBounds)
    {
        var changed = !ReferenceEquals(fog, _fog) || _flat != GroundLift.IsFlat;
        bool redraw = changed || _reveal != fog.EditorReveal;
        if (changed)
        {
            _fog = fog;
            _flat = GroundLift.IsFlat;
            _coverage = null;
        }
        _reveal = fog.EditorReveal;
        if (!_reveal && _coverage == null)
        {
            _coverage = new FogCoverage(fog);
            _clouds.SetShaderParameter("coverage", _coverage.Texture);
            _clouds.SetShaderParameter("mapping", _coverage.Mapping);
            _revision = fog.ExploredRevision;
        }
        else if (!_reveal && _revision != fog.ExploredRevision)
        {
            _coverage!.Refresh(fog);
            _revision = fog.ExploredRevision;
        }
        if (!_bounds.Encloses(visibleWorldBounds) || redraw)
        {
            _bounds = visibleWorldBounds.Grow(96);
            QueueRedraw();
        }
    }

    public override void _Draw()
    {
        if (!_reveal && _coverage != null) DrawRect(_bounds, Colors.White);
    }
}
