using Godot;
using Stratezone.Simulation;

namespace Stratezone.Presentation.World3D;

/// <summary>One world-space sun and sky, reproduced in each of the mission's two independent 3D worlds.</summary>
internal sealed class MissionDaylight
{
    internal sealed record Profile(Vector3 SunDirection, Color Sun, float Energy, Color Sky, float Ambient, float Fill);

    // Short warm shadows in the meadow. Raking light across the Ridge brings out the slopes.
    internal static readonly Profile Meadow = new(new(0.68f, -1, -0.38f), new("fff1d7"), 1.89f, new("cde6ff"), 0.55f, 0.74f);
    private static readonly Profile Ridge = new(new(-1.12f, -1, 0.53f), new("ffdeb5"), 2.3f, new("b9d6ff"), 0.64f, 1.02f);

    internal static Profile For(string missionId) => missionId == ContentIds.Missions.WellsAtTheRidge ? Ridge : Meadow;

    private readonly DirectionalLight3D _sun = new()
    {
        Name = "Sun", ShadowEnabled = true, DirectionalShadowMode = DirectionalLight3D.ShadowMode.Orthogonal,
        DirectionalShadowMaxDistance = 230, ShadowBias = 0.025f, ShadowNormalBias = 0.6f
    };
    private readonly DirectionalLight3D _fill = new() { Name = "SkyFill" };
    private readonly Godot.Environment _sky = new() { AmbientLightSource = Godot.Environment.AmbientSource.Color };
    private readonly Camera3D _camera;
    private readonly bool _terrain;
    private bool _high;

    internal MissionDaylight(SubViewport view, Camera3D camera, bool terrain)
    {
        _camera = camera;
        _terrain = terrain;
        camera.Environment = _sky;
        view.AddChild(_sun);
        view.AddChild(_fill);
    }

    internal void Apply(Profile profile, bool high)
    {
        _high = high;
        // Standard caches contact shading with the ground. High also shades armor, roofs and equipment.
        _sky.SsaoEnabled = _terrain || high;
        _sky.SsaoRadius = !high ? 1.1f : _terrain ? 1.65f : 0.55f;
        _sky.SsaoIntensity = !high ? 2.2f : _terrain ? 3.6f : 2.1f;
        _sky.SsaoLightAffect = high ? 0.65f : 0.45f;
        // A fixed filter keeps small moving silhouettes free of noise at RTS scale.
        _sun.ShadowBlur = high ? 1.45f : 1;
        _sun.LookAt(profile.SunDirection);
        _sun.LightColor = profile.Sun;
        _sun.LightEnergy = profile.Energy * (high ? 1.13f : 1);
        // Bounce from the front keeps helmets, uniforms and building entrances readable under a low backlight.
        _fill.LookAt(new Vector3(-profile.SunDirection.X * 0.63f, -0.42f, -profile.SunDirection.Z * 1.65f));
        _fill.LightColor = profile.Sky;
        _fill.LightEnergy = profile.Fill * (high ? 0.88f : 1);
        _sky.AmbientLightColor = profile.Sky;
        _sky.AmbientLightEnergy = profile.Ambient * (high ? 0.91f : 1);
    }

    internal void Align(Vector2 center, float size)
    {
        _camera.Size = size;
        _camera.Position = MissionUnitLayer.Flat(center) + new Vector3(0, 100, 100);
        // An orthographic shadow map covers the entire camera depth. At 45 degrees the visible
        // ground spans one screen height in depth. Keep room above it for hills, models and effects.
        float distance = Mathf.Sqrt(2) * 100;
        _camera.Near = _high ? Mathf.Max(1, distance - size * 0.5f - 40) : 1;
        _camera.Far = _high ? Mathf.Min(300, distance + size * 0.5f + 16) : 300;
    }
}
