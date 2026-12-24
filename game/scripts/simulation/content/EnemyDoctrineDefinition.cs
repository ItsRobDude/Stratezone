using System.Text.Json;

namespace Stratezone.Simulation.Content;

public sealed record EnemyAdaptationSettings(int AfterLostGroups, float MemorySeconds, float LossRadius,
    bool CutPower, int Guardians)
{
    public bool Enabled => AfterLostGroups > 0 && MemorySeconds > 0;
}

public enum EnemyRecall
{
    Never,
    Home,
    Always
}

// How an enemy force thinks. game/data/ai/enemy_doctrines.json holds the shared records, and a mission
// overrides single fields. docs/content-data-spec.md explains every field.
public sealed record EnemyDoctrineDefinition
{
    public const string BasicId = "ai_doctrine_basic";
    public const string AnyKnownBuilding = "any_known_building";
    public const string AnyKnownUnit = "any_known_unit";

    public required string Id { get; init; }

    public required float HomeRadius { get; init; }
    public required bool HomeAlarmNeedsSight { get; init; }
    public required float PursuitRange { get; init; }
    public required float RetreatHealthRatio { get; init; }
    public required float RecoverHealthRatio { get; init; }
    public required float ScoutDelaySeconds { get; init; }

    public required float IncomeMultiplier { get; init; }
    public required bool SaveForRebuilds { get; init; }
    public required int PylonReserve { get; init; }
    public required int ArmyLimit { get; init; }
    public required IReadOnlyDictionary<string, float> TroopMix { get; init; }
    public required IReadOnlyList<string> EmergencyUnitIds { get; init; }
    public required float EmergencyProductionCooldownSeconds { get; init; }
    public required float RaidMemorySeconds { get; init; }
    public required float RaidRebuildRadius { get; init; }
    public required IReadOnlyList<string> GuardUnitIds { get; init; }
    public required IReadOnlyList<IReadOnlyList<string>> RebuildOrder { get; init; }

    public required bool AttackInWaves { get; init; }
    public required EnemyAdaptationSettings Adaptation { get; init; }
    public required float RegroupSeconds { get; init; }
    public required int HomeDefenders { get; init; }
    public required EnemyRecall RecallAttackers { get; init; }
    public required IReadOnlyList<string> AttackFocus { get; init; }
    public required IReadOnlyList<IReadOnlyList<string>> AttackTargets { get; init; }
    public required bool RemembersBuildings { get; init; }
    public required IReadOnlyList<string> HuntUnitIds { get; init; }

    public required IReadOnlyList<IReadOnlyList<string>> DefendBuildings { get; init; }
    public required float HeldGroundRadius { get; init; }
    public required float ReactionSeconds { get; init; }
    public required float AlarmQuietSeconds { get; init; }
    public required int HelpSize { get; init; }
    public required int RetakeSize { get; init; }
    public required float RetakeDelaySeconds { get; init; }
    public required float HoldSeconds { get; init; }
    public required float LuredWaitSeconds { get; init; }
    public required float KneelDelaySeconds { get; init; }
    public required float Confidence { get; init; }

    // Position in a priority list, where an earlier group matters more. Anything unlisted comes last.
    public static int RankOf(IReadOnlyList<IReadOnlyList<string>> groups, string id)
    {
        for (var index = 0; index < groups.Count; index++)
        {
            if (groups[index].Contains(id, StringComparer.Ordinal)) return index;
        }

        return groups.Count;
    }

    // Shared records stay as JSON until every mission is loaded, so that an override can replace single fields.
    internal static Dictionary<string, JsonElement> LoadRecords(IGameDataReader reader, string path)
    {
        using var document = JsonDocument.Parse(reader.ReadAllText(path));
        return document.RootElement.GetProperty("records").EnumerateArray()
            .ToDictionary(record => record.GetProperty("id").GetString()!, record => record.Clone(), StringComparer.Ordinal);
    }

    internal static EnemyDoctrineDefinition Read(JsonElement record, JsonElement? overrides = null)
    {
        foreach (var change in overrides?.EnumerateObject() ?? default)
        {
            if (change.Name == "id" || !record.TryGetProperty(change.Name, out _))
                throw new InvalidDataException($"Enemy doctrine override '{change.Name}' is not a doctrine field.");
        }

        JsonElement Field(string name) =>
            overrides is { } changes && changes.TryGetProperty(name, out var changed) ? changed : record.GetProperty(name);
        float Number(string name) => Field(name).GetSingle();
        int Count(string name) => Field(name).GetInt32();
        bool Flag(string name) => Field(name).GetBoolean();
        string[] Ids(string name) => Field(name).EnumerateArray().Select(id => id.GetString()!).ToArray();
        IReadOnlyList<string>[] Groups(string name) => Field(name).EnumerateArray()
            .Select(IReadOnlyList<string> (group) => group.EnumerateArray().Select(id => id.GetString()!).ToArray())
            .ToArray();

        return new EnemyDoctrineDefinition
        {
            Id = record.GetProperty("id").GetString()!,
            HomeRadius = Number("home_radius"),
            HomeAlarmNeedsSight = Flag("home_alarm_needs_sight"),
            PursuitRange = Number("pursuit_range"),
            RetreatHealthRatio = Number("retreat_health_ratio"),
            RecoverHealthRatio = Number("recover_health_ratio"),
            ScoutDelaySeconds = Number("scout_delay_seconds"),
            IncomeMultiplier = Number("income_multiplier"),
            SaveForRebuilds = Flag("save_for_rebuilds"),
            PylonReserve = Count("pylon_reserve"),
            ArmyLimit = Count("army_limit"),
            TroopMix = Field("troop_mix").EnumerateObject()
                .ToDictionary(entry => entry.Name, entry => entry.Value.GetSingle(), StringComparer.Ordinal),
            EmergencyUnitIds = Ids("emergency_unit_ids"),
            EmergencyProductionCooldownSeconds = Number("emergency_production_cooldown_seconds"),
            RaidMemorySeconds = Number("raid_memory_seconds"),
            RaidRebuildRadius = Number("raid_rebuild_radius"),
            GuardUnitIds = Ids("guard_unit_ids"),
            RebuildOrder = Groups("rebuild_order"),
            AttackInWaves = Flag("attack_in_waves"),
            Adaptation = new EnemyAdaptationSettings(Count("adapt_after_lost_groups"), Number("adapt_memory_seconds"),
                Number("adapt_loss_radius"), Flag("adapt_cut_power"), Count("adapt_guardians")),
            RegroupSeconds = Number("regroup_seconds"),
            HomeDefenders = Count("home_defenders"),
            RecallAttackers = Field("recall_attackers").GetString() switch
            {
                "never" => EnemyRecall.Never,
                "home" => EnemyRecall.Home,
                "always" => EnemyRecall.Always,
                var other => throw new InvalidDataException($"Unknown recall_attackers value '{other}'.")
            },
            AttackFocus = Ids("attack_focus"),
            AttackTargets = Groups("attack_targets"),
            RemembersBuildings = Flag("remembers_buildings"),
            HuntUnitIds = Ids("hunt_unit_ids"),
            DefendBuildings = Groups("defend_buildings"),
            HeldGroundRadius = Number("held_ground_radius"),
            ReactionSeconds = Number("reaction_seconds"),
            AlarmQuietSeconds = Number("alarm_quiet_seconds"),
            HelpSize = Count("help_size"),
            RetakeSize = Count("retake_size"),
            RetakeDelaySeconds = Number("retake_delay_seconds"),
            HoldSeconds = Number("hold_seconds"),
            LuredWaitSeconds = Number("lured_wait_seconds"),
            KneelDelaySeconds = Number("kneel_delay_seconds"),
            Confidence = Number("confidence")
        };
    }
}
