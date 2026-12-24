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

    internal MissionDaylight(SubViewport view, Camera3D camera, Profile profile, bool terrain)
    {
        camera.Environment = _sky;
        view.AddChild(_sun);
        view.AddChild(_fill);
        // Contact shading under rocks and trees is cached with the ground.
        _sky.SsaoEnabled = terrain;
        _sky.SsaoRadius = 1.1f;
        _sky.SsaoIntensity = 2.2f;
        _sky.SsaoLightAffect = 0.45f;
        Apply(profile);
    }

    internal void Apply(Profile profile)
    {
        _sun.LookAt(profile.SunDirection);
        _sun.LightColor = profile.Sun;
        _sun.LightEnergy = profile.Energy;
        // Bounce from the front keeps helmets, uniforms and building entrances readable under a low backlight.
        _fill.LookAt(new Vector3(-profile.SunDirection.X * 0.63f, -0.42f, -profile.SunDirection.Z * 1.65f));
        _fill.LightColor = profile.Sky;
        _fill.LightEnergy = profile.Fill;
        _sky.AmbientLightColor = profile.Sky;
        _sky.AmbientLightEnergy = profile.Ambient;
    }
}
