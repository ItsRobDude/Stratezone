using System.Text.Json;

namespace Stratezone.Simulation.Content;

// How kneeling and cover make shots miss. docs/content-data-spec.md explains every field.
public sealed record CombatRulesDefinition(
    float KneelDelaySeconds,
    float KneelMissChance,
    float CoverReach,
    float MaxMissChance,
    float MissMemory,
    IReadOnlyList<string> AimedDamageTypes)
{
    public static CombatRulesDefinition Load(IGameDataReader reader, string path)
    {
        using var document = JsonDocument.Parse(reader.ReadAllText(path));
        var record = document.RootElement.GetProperty("records")[0];
        return new CombatRulesDefinition(
            record.GetProperty("kneel_delay_seconds").GetSingle(),
            record.GetProperty("kneel_miss_chance").GetSingle(),
            record.GetProperty("cover_reach").GetSingle(),
            record.GetProperty("max_miss_chance").GetSingle(),
            record.GetProperty("miss_memory").GetSingle(),
            record.GetProperty("aimed_damage_types").EnumerateArray().Select(type => type.GetString() ?? string.Empty).ToArray());
    }
}
