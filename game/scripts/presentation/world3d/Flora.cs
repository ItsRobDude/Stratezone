namespace Stratezone.Presentation.World3D;

internal sealed record TreeSpecies(string Model, float Smallest, float Largest);

/// <summary>What grows on a map. The map's biome picks it. A species listed twice is twice as common.</summary>
internal sealed record Flora(TreeSpecies[] Trees)
{
    /// <summary>Meters between two trunks, and between the outer trunks and the edge of the wood.</summary>
    public float Spacing { get; init; } = 2.5f;
    public float Margin { get; init; } = 1.2f;

    /// <summary>Clumps in a wood for every meter of its radius.</summary>
    public float Shrubs { get; init; } = 5;
    public float Ferns { get; init; }

    /// <summary>Boulders and outcrops are as grey as the cliffs instead of brown.</summary>
    public bool GreyRock { get; init; }

    /// <summary>Fallen logs and stumps in a wood for every square meter.</summary>
    public float DeadWood { get; init; }

    /// <summary>How likely lily pads float beside a place on the shore.</summary>
    public float LilyPads { get; init; }

    /// <summary>Stones lie around the wells.</summary>
    public bool StonyWells { get; init; }

    /// <summary>How likely a small tree stands on a square meter of cliff.</summary>
    public float OnCliffs { get; init; }

    public static readonly Flora Meadow = new(
    [
        new("conifer_broad", 0.77f, 1.1f), new("scots_pine_tall", 0.77f, 1.1f),
        new("silver_birch_clump", 0.77f, 1.1f), new("sessile_oak_gnarled", 0.77f, 1.1f)
    ]);

    // The pines are the tallest trees we have. At full size they would hide the road behind them.
    private static readonly TreeSpecies FullPine = new("trees/pine_a", 0.52f, 0.92f);
    private static readonly TreeSpecies LeanPine = new("trees/pine_b", 0.58f, 1);
    private static readonly Flora Evergreen = new([FullPine, LeanPine, FullPine, LeanPine, new("conifer_slender", 0.65f, 1.12f)])
    {
        Spacing = 1.55f, Margin = 0.45f, Shrubs = 1.2f, Ferns = 4, OnCliffs = 0.07f, GreyRock = true,
        DeadWood = 0.02f, LilyPads = 0.4f, StonyWells = true
    };

    public static Flora For(string biome) => biome == "lake_pine_forest" ? Evergreen : Meadow;
}
