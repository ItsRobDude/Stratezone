using Godot;

namespace Stratezone.Presentation.World3D;

// Low, walkable seam, including the stone apron beneath the Extractor's open bore.
internal static class OreSeam
{
    private static readonly string[] Rim = ["423128", "675443", "775538", "925137", "ca7646"];
    private static readonly string[] Clay = ["5a5144", "63432b", "845538", "5e3829", "392e2b", "a9663b"];
    private static readonly string[] Shadow = ["482f26", "5b392c", "4c3e39", "393032", "79482f"];
    private static readonly string[] Ore = ["e49628", "ecac40", "ffcc58", "f79026", "cb601c", "ec863b"];
    private static readonly string[] Spent = ["6e6761", "56514b", "76655c", "49473f", "58524d"];

    public static ArrayMesh Build(bool dry)
    {
        var random = new Random(91298);
        float Range(float min, float max) => Mathf.Lerp(min, max, random.NextSingle());
        using var mesh = new SurfaceTool();
        mesh.Begin(Mesh.PrimitiveType.Triangles);
        static Vector3 Point(float a, float r, float y) => new(Mathf.Cos(a) * r, y, Mathf.Sin(a) * r);

        void Face(Vector3 a, Vector3 b, Vector3 c, Color color)
        {
            var normal = (b - a).Cross(c - a).Normalized();
            mesh.SetNormal(normal.Y < 0 ? -normal : normal);
            mesh.SetColor(color.SrgbToLinear());
            mesh.AddVertex(a);
            mesh.AddVertex(b);
            mesh.AddVertex(c);
        }

        const int sides = 27;
        float[] radii = [0.002f, 0.53f, 0.725f, 0.827f, 0.943f, 1.18f];
        float[] heights = [-0.23f, -0.19f, -0.134f, -0.06f, 0.024f, -0.021f];
        var previous = new Vector3[sides];
        for (var k = 0; k < radii.Length; k++)
        {
            var ring = new Vector3[sides];
            for (var i = 0; i < sides; i++)
                ring[i] = Point(Mathf.Tau * i / sides + 0.046f * k, radii[k] + Range(-0.06f, 0.06f), heights[k] + Range(-0.02f, 0.02f));
            if (k > 0)
            {
                for (var i = 0; i < sides; i++)
                {
                    var j = (i + 1) % sides;
                    var color = new Color(dry ? "625d55" : Rim[k - 1]).Darkened(Range(0.01f, 0.32f));
                    Face(previous[i], previous[j], ring[i], color);
                    Face(ring[i], previous[j], ring[j], color.Darkened(0.09f));
                }
            }
            previous = ring;
        }

        Span<Vector3> bottom = stackalloc Vector3[6];
        Span<Vector3> top = stackalloc Vector3[6];
        for (var i = 0; i < 237; i++)
        {
            var outer = i >= 88;
            var angle = Range(0, Mathf.Tau);
            var distance = i >= 179 ? Range(0.78f, 1.23f) : outer ? Range(0.95f, 2.48f) : Mathf.Sqrt(random.NextSingle());
            var radius = outer ? Range(0.023f, 0.164f) : Range(0.058f, 0.198f);
            var y = outer ? -0.023f : -0.228f + 0.201f * Mathf.SmoothStep(0.43f, 0.97f, distance);
            var bright = !dry && distance < 0.7f && (Mathf.Sin(angle * 2 + distance * 3) > -0.47f || random.NextSingle() < 0.33f);
            var palette = dry ? Spent : bright ? Ore : distance < 1.14f ? Shadow : Clay;
            var shade = new Color(palette[random.Next(palette.Length)]);
            var height = radius * Range(0.48f, 1.36f) * (outer ? 0.58f : 1f) + (bright ? 0.105f : 0);
            var foot = Point(angle, distance, y);
            var peak = foot + Point(angle, 0.35f * radius, height);
            var count = random.Next(4, 7);
            for (var j = 0; j < count; j++)
            {
                var delta = Point(Mathf.Tau * j / count, radius * Range(0.78f, 1.08f), 0);
                bottom[j] = foot + delta;
                top[j] = peak + delta * Range(0.44f, 0.83f) - Vector3.Up * height * Range(0.1f, 0.35f);
            }
            for (var j = 0; j < count; j++)
            {
                var next = (j + 1) % count;
                Face(bottom[j], bottom[next], top[j], shade.Darkened(0.3f));
                Face(bottom[next], top[next], top[j], shade.Darkened(0.2f));
                Face(top[j], top[next], peak, shade);
            }
        }
        return mesh.Commit();
    }
}
