using Godot;
using Stratezone.Presentation.World3D;
using Stratezone.Simulation;

// The ground projects straight north. Cache the vertical strips covered by each cell once,
// including the extra height of the rocks on steep slopes. Store columns contiguously.
internal sealed class FogCoverage
{
    private const int Strips = 8;
    private const int Border = 24;
    private readonly record struct Strip(int Top, int CliffTop, int End);
    private readonly Strip[] _strips;
    private readonly byte[] _outside;
    private readonly byte[] _mask;
    private readonly int _columns;
    private readonly int _height;
    private readonly float _step;
    private readonly Vector2 _origin;
    private readonly Image _image = new();
    internal ImageTexture Texture { get; }
    internal Vector4 Mapping { get; }

    internal FogCoverage(FogOfWarState fog)
    {
        _step = fog.CellSize / Strips;
        _columns = Mathf.FloorToInt((fog.MaxX - fog.MinX) / fog.CellSize) + 1;
        var rows = Mathf.FloorToInt((fog.MaxY - fog.MinY) / fog.CellSize) + 1;
        int lift = Mathf.CeilToInt(GroundLift.MaximumLift / _step);
        _origin = new(fog.MinX - Border * _step, fog.MinY - (Border + lift) * _step);
        // Align the four mip levels used by the cloud edge to the same map coordinates.
        static int Align(int pixels) => (pixels + 15) & ~15;
        var width = Align(_columns * Strips + 2 * Border);
        _height = Align(rows * Strips + 2 * Border + lift);
        Mapping = new(_origin.X, _origin.Y, 1 / (width * _step), 1 / (_height * _step));
        _outside = new byte[width * _height];
        Array.Fill(_outside, byte.MaxValue);
        _strips = new Strip[rows * _columns * Strips];
        for (int x = 0; x < _columns * Strips; x++)
        {
            float left = fog.MinX + x * _step, right = left + _step;
            if (right > fog.MaxX) continue;
            var offset = (x + Border) * _height;
            var first = Mathf.CeilToInt(Math.Max(Project(left, fog.MinY), Project(right, fog.MinY)));
            var last = Mathf.FloorToInt(Math.Min(Project(left, fog.MaxY), Project(right, fog.MaxY)));
            if (last > first) Array.Clear(_outside, offset + first, last - first);
            for (int y = 0; y < rows; y++)
                _strips[y * _columns * Strips + x] = ProjectCell(left, fog.MinY + y * fog.CellSize, offset);
        }
        _mask = new byte[_outside.Length];
        Refresh(fog);
        Texture = ImageTexture.CreateFromImage(_image);
    }

    private float Project(float x, float y) => (GroundLift.ToCanvas(new Vector2(x, y)).Y - _origin.Y) / _step;

    private Strip ProjectCell(float x, float y, int offset)
    {
        float a = Project(x, y), b = Project(x + _step, y);
        float top = Math.Min(a, b), bottom = Math.Max(a, b), cliff = top;
        for (int j = 1; j <= Strips; j++)
        {
            float c = Project(x, y + j * _step), d = Project(x + _step, y + j * _step);
            if (Math.Max(Math.Abs(c - a - 1), Math.Abs(b - a)) > .25f)
            {
                float rock = Math.Min(a, b) - HeightField.CellSize / _step;
                cliff = Math.Min(cliff, rock);
                if (j > 1) top = Math.Min(top, rock);
            }
            top = Math.Min(top, Math.Min(c, d));
            bottom = Math.Max(bottom, Math.Max(c, d));
            (a, b) = (c, d);
        }
        return new(offset + Mathf.FloorToInt(top), offset + Mathf.FloorToInt(Math.Min(top, cliff)),
            offset + Mathf.CeilToInt(bottom));
    }

    internal void Refresh(FogOfWarState fog)
    {
        _outside.CopyTo(_mask, 0);
        foreach (var cell in fog.GetUnexploredCells())
        {
            bool northHidden = cell.Y == 0 || !fog.IsExplored(new(cell.Center.X, cell.Center.Y - cell.Size));
            int first = (cell.Y * _columns + cell.X) * Strips;
            foreach (ref readonly var strip in _strips.AsSpan(first, Strips))
            {
                int top = northHidden ? strip.CliffTop : strip.Top;
                _mask.AsSpan(top, strip.End - top).Fill(byte.MaxValue);
            }
        }
        _image.SetData(_height, _mask.Length / _height, false, Image.Format.R8, _mask);
        _image.GenerateMipmaps();
        Texture?.Update(_image);
    }
}
