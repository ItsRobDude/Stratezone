"""Rules for kneeling and cover data: the combat rules, who can kneel, and what gives cover.

CombatRulesDefinition.cs reads the same fields. docs/content-data-spec.md explains them.
"""

from __future__ import annotations

from typing import Any

from enemy_ai_rules import is_number

RULES_ID = "combat_rules_default"
DAMAGE_TYPES = {"ballistic", "energy", "explosive"}
# Field name to its lowest and highest allowed value. At a miss chance of 1 nobody could ever be hit.
RULE_RANGES = {
    "kneel_delay_seconds": (0.0, 60.0),
    "kneel_miss_chance": (0.0, 0.9),
    "cover_reach": (0.0, 10.0),
    "max_miss_chance": (0.0, 0.9),
    "miss_memory": (0.0, 1.0),
}


def validate_combat_rules(records: dict[str, dict[str, Any]]) -> list[str]:
    errors: list[str] = []
    rules = records.get(RULES_ID)
    others = [record_id for record_id in records if record_id.startswith("combat_rules_") and record_id != RULES_ID]
    errors.extend(f"{records[record_id]['_source_path']}: {record_id} is never read, only {RULES_ID} is" for record_id in others)
    if rules is None:
        return [*errors, f"data/combat/combat_rules.json: missing {RULES_ID}"]

    source = f"{rules['_source_path']}: {RULES_ID}"
    for field, (low, high) in RULE_RANGES.items():
        value = rules.get(field)
        if not is_number(value) or not low <= value <= high:
            errors.append(f"{source}.{field} must be a number from {low:g} to {high:g}")
    aimed = rules.get("aimed_damage_types")
    if not isinstance(aimed, list) or not all(isinstance(kind, str) and kind in DAMAGE_TYPES for kind in aimed):
        errors.append(f"{source}.aimed_damage_types may only list {', '.join(sorted(DAMAGE_TYPES))}")
    if errors:
        return errors

    limit = rules["max_miss_chance"]
    if rules["kneel_miss_chance"] > limit:
        errors.append(f"{source}.kneel_miss_chance is above max_miss_chance, so part of it does nothing")
    for record_id, record in records.items():
        if "can_kneel" in record and not isinstance(record["can_kneel"], bool):
            errors.append(f"{record['_source_path']}: {record_id}.can_kneel must be true or false")
        regions = record.get("terrain_regions")
        for region in regions if isinstance(regions, list) else []:
            if not isinstance(region, dict) or "cover" not in region:
                continue
            cover = region["cover"]
            if not is_number(cover) or not 0 <= cover <= limit:
                errors.append(f"{record['_source_path']}: {record_id} region {region.get('id')} cover must be from 0 to max_miss_chance ({limit:g})")
    return errors
