using Godot;
using Stratezone.Simulation.Content;
using static Stratezone.Presentation.World3D.MissionTerrain;

namespace Stratezone.Presentation.World3D;

/// <summary>
/// The map's round "rocks" regions as piles of the same grey blocks the cliffs are made of. Circles that overlap grow
/// into one crag. Only biomes with grey rock have them.
/// </summary>
internal sealed class Crags
{
    /// <summary>Its blocks are smaller than the ones in a cliff. This is how far they reach past their middles.</summary>
    public const float BlockReach = 0.6f;
    private readonly (Vector2 Center, float Radius)[] _piles;

    public Crags(MapDefinition map) => _piles = Flora.For(map.Biome).GreyRock
        ? [.. map.TerrainRegions.Where(region => MeadowScatter.IsCore(region) && region.Tags.Contains("rocks"))
            .Select(region => (Meters(region.Center), region.Radius / ScaleFactor))]
        : [];

    public IEnumerable<Vector2> Centers => _piles.Select(pile => pile.Center);

    /// <summary>Whether a block may stand here and stay inside what the map blocks.</summary>
    public bool Holds(Vector2 at) => _piles.Any(pile => at.DistanceTo(pile.Center) < pile.Radius - BlockReach * 0.9f);

    public bool Covers(Vector2 at, float margin = 0) => _piles.Any(pile => at.DistanceTo(pile.Center) < pile.Radius + margin);

    /// <summary>How far the rock stands above the ground. Taller where it is wider.</summary>
    public float Rise(Vector2 at)
    {
        var rise = 0f;
        foreach (var (center, radius) in _piles)
        {
            var away = at.DistanceTo(center) / radius;
            if (away < 1) rise = Mathf.Max(rise, Mathf.Clamp(0.45f + 0.8f * radius, 0.9f, 3) * (1 - away * away));
        }
        return rise;
    }
}
