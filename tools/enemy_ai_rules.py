"""Rules for enemy behavior data: the shared doctrines and each mission's enemy_ai_profile.

EnemyDoctrineDefinition.cs reads the same fields. docs/content-data-spec.md explains them.
"""

from __future__ import annotations

from typing import Any


# Field name to kind. Every shared doctrine carries every field; a mission overrides single ones.
DOCTRINE_FIELDS = {
    "home_radius": "number",
    "home_alarm_needs_sight": "flag",
    "pursuit_range": "number",
    "retreat_health_ratio": "ratio",
    "recover_health_ratio": "ratio",
    "scout_delay_seconds": "number",
    "income_multiplier": "number",
    "save_for_rebuilds": "flag",
    "pylon_reserve": "count",
    "army_limit": "count",
    "troop_mix": "unit_weights",
    "emergency_unit_ids": "units",
    "emergency_production_cooldown_seconds": "number",
    "raid_memory_seconds": "number",
    "raid_rebuild_radius": "number",
    "guard_unit_ids": "units",
    "rebuild_order": "building_groups",
    "attack_in_waves": "flag",
    "adapt_after_lost_groups": "count",
    "adapt_memory_seconds": "number",
    "adapt_loss_radius": "number",
    "adapt_cut_power": "flag",
    "adapt_guardians": "count",
    "regroup_seconds": "number",
    "home_defenders": "count",
    "recall_attackers": "recall",
    "attack_focus": "focus",
    "attack_targets": "building_groups",
    "remembers_buildings": "flag",
    "hunt_unit_ids": "units",
    "defend_buildings": "building_groups",
    "held_ground_radius": "number",
    "reaction_seconds": "number",
    "alarm_quiet_seconds": "number",
    "help_size": "count",
    "retake_size": "count",
    "retake_delay_seconds": "number",
    "hold_seconds": "number",
    "lured_wait_seconds": "number",
    "kneel_delay_seconds": "number",
    "confidence": "number",
}
ENEMY_FACTION = "faction_private_military"
FOCUS_KEYWORDS = {"any_known_building", "any_known_unit"}
# Used by every mission with an enemy. A profile may name another marker instead.
DEFAULT_MARKERS = {"hub_marker": "enemy_base", "extractor_marker": "enemy_extractor", "rally_marker": "enemy_rally"}
PROFILE_FIELDS = {
    "id",
    "doctrine_id",
    "doctrine_overrides",
    "first_rebuild_delay_seconds",
    "first_central_well_rebuild_delay_seconds",
    "first_attack_delay_seconds",
    "first_patrol_delay_seconds",
    "patrol_interval_seconds",
    "rebuild_cooldown_seconds",
    "production_cooldown_seconds",
    "attack_group_sizes",
    "patrol_group_size",
    "max_patrol_dispatches",
    "central_well_interest",
    "expand_after_home_well_depletion",
    "central_well_rebuild_cooldown_seconds",
    "max_central_well_rebuilds",
    "pressure_slowdown_multiplier",
    "train_time_multiplier",
    "random_seed",
    "hub_marker",
    "extractor_marker",
    "rally_marker",
    "central_island_attack_via_bridge_id",
    "patrol_markers",
    "wall_guard_markers",
    "wall_guard_min_materials",
    "rebuild_sites",
}


def merged_doctrine(profile: dict[str, Any], records: dict[str, dict[str, Any]]) -> dict[str, Any]:
    """The doctrine a mission really plays with."""
    return {**records.get(profile.get("doctrine_id", "ai_doctrine_basic"), {}), **profile.get("doctrine_overrides", {})}


def is_number(value: Any) -> bool:
    """JSON numbers only: Python treats true/false as ints, but the C# loader rejects them."""
    return isinstance(value, (int, float)) and not isinstance(value, bool)


def is_count(value: Any) -> bool:
    """What the C# loader can read as an int, 0 or more."""
    return isinstance(value, int) and not isinstance(value, bool) and 0 <= value < 2**31


def _id_errors(label: str, value: Any, prefix: str, records: dict[str, Any], also: set[str] = frozenset()) -> list[str]:
    if not isinstance(value, list):
        return [f"{label} must be a list"]
    return [
        f"{label} names unknown id '{entry}'"
        for entry in value
        if entry not in also and not (isinstance(entry, str) and entry.startswith(prefix) and entry in records)
    ]


def _field_errors(label: str, kind: str, value: Any, records: dict[str, Any], markers: set[str]) -> list[str]:
    if kind == "number":
        return [] if is_number(value) and value >= 0 else [f"{label} must be a non-negative number"]
    if kind == "ratio":
        return [] if is_number(value) and 0 <= value <= 1 else [f"{label} must be between 0 and 1"]
    if kind == "count":
        return [] if is_count(value) else [f"{label} must be a non-negative integer"]
    if kind == "flag":
        return [] if isinstance(value, bool) else [f"{label} must be true or false"]
    if kind == "recall":
        return [] if value in ("never", "home", "always") else [f"{label} must be never, home or always"]
    if kind == "units":
        return _id_errors(label, value, "unit_", records)
    if kind == "unit_weights":
        if not isinstance(value, dict) or not all(is_number(weight) and weight > 0 for weight in value.values()):
            return [f"{label} must give each unit id a positive weight"]
        return _id_errors(label, list(value), "unit_", records)
    if kind == "building_groups":
        if not isinstance(value, list):
            return [f"{label} must be a list of building id groups"]
        return [error for group in value for error in _id_errors(label, group, "building_", records)]
    # An attack can aim at a building, a unit, a mission marker, or whatever the enemy has seen.
    units = {record_id for record_id in records if record_id.startswith("unit_")}
    errors = _id_errors(label, value, "building_", records, units | markers | FOCUS_KEYWORDS)
    if not errors and len(set(value)) < len(value):
        errors.append(f"{label} names the same target twice")
    return errors


def _doctrine_errors(label: str, fields: dict[str, Any], records: dict[str, Any], markers: set[str]) -> list[str]:
    errors = [f"{label} has unknown field '{name}'" for name in fields if name not in DOCTRINE_FIELDS]
    for name, kind in DOCTRINE_FIELDS.items():
        if name in fields:
            errors.extend(_field_errors(f"{label}.{name}", kind, fields[name], records, markers))
    return errors


def _profile_errors(label: str, record: dict[str, Any], profile: dict[str, Any], records: dict[str, Any]) -> list[str]:
    errors = [f"{label} has unknown field '{name}'" for name in profile if name not in PROFILE_FIELDS]
    if not isinstance(profile.get("id"), str) or not profile["id"]:
        errors.append(f"{label}.id must be a name")
    # Leave a field out to get its default. The game cannot read an explicit null.
    nulls = [name for name, value in profile.items() if value is None and name != "id"]
    if nulls:
        return errors + [f"{label}.{name} must not be null" for name in nulls]
    markers = {marker.get("id") for marker in record.get("mission_markers", []) if isinstance(marker, dict)}

    for field, default in DEFAULT_MARKERS.items():
        marker = profile.get(field, default)
        if marker not in markers:
            errors.append(f"{label}.{field} references missing mission marker '{marker}'")

    if not isinstance(profile.get("expand_after_home_well_depletion", False), bool):
        errors.append(f"{label}.expand_after_home_well_depletion must be true or false")

    sizes = profile.get("attack_group_sizes")
    if sizes is not None and (not isinstance(sizes, list) or not sizes or not all(is_count(size) and size > 0 for size in sizes)):
        errors.append(f"{label}.attack_group_sizes must be a list of positive integers")

    sites = profile.get("rebuild_sites", [])
    if not isinstance(sites, list):
        return errors + [f"{label}.rebuild_sites must be a list"]
    for index, site in enumerate(sites):
        where = f"{label}.rebuild_sites[{index}]"
        if not isinstance(site, dict):
            errors.append(f"{where} must be an object")
            continue
        errors.extend(f"{where} has unknown field '{name}'" for name in site if name not in ("building_id", "marker", "only_for_well"))
        if not str(site.get("building_id", "")).startswith("building_"):
            errors.append(f"{where}.building_id must name a building")
        if site.get("marker") not in markers:
            errors.append(f"{where} references missing mission marker '{site.get('marker')}'")
        if not isinstance(site.get("only_for_well", False), bool):
            errors.append(f"{where}.only_for_well must be true or false")

    if not str(profile.get("doctrine_id", "")).startswith("ai_doctrine_"):
        errors.append(f"{label}.doctrine_id must name a shared doctrine")
        return errors

    overrides = profile.get("doctrine_overrides", {})
    if not isinstance(overrides, dict):
        return [*errors, f"{label}.doctrine_overrides must be an object"]
    errors.extend(_doctrine_errors(f"{label}.doctrine_overrides", overrides, records, markers))

    merged = merged_doctrine(profile, records)
    retreat, recover = merged.get("retreat_health_ratio"), merged.get("recover_health_ratio")
    if is_number(retreat) and is_number(recover) and retreat >= recover:
        errors.append(f"{label}: troops must recover above the health they retreat at")
    return errors


def _has_enemy(record: dict[str, Any]) -> bool:
    entities = record.get("starting_entities")
    return isinstance(entities, list) and any(isinstance(entity, dict) and entity.get("faction_id") == ENEMY_FACTION for entity in entities)


def validate_enemy_ai(records: dict[str, dict[str, Any]]) -> list[str]:
    errors: list[str] = []
    for record_id, record in records.items():
        source = record.get("_source_path", "data")
        if record_id.startswith("ai_doctrine_"):
            fields = {name: value for name, value in record.items() if name not in ("id", "_source_path")}
            errors.extend(f"{source}: {record_id} is missing '{name}'" for name in DOCTRINE_FIELDS if name not in fields)
            errors.extend(f"{source}: {error}" for error in _doctrine_errors(record_id, fields, records, set()))
        elif record_id.startswith("mission_") and record.get("enemy_ai_profile") is None and _has_enemy(record):
            # Without one the enemy would play by the test fixture, with First Landing's old building sites.
            errors.append(f"{source}: {record_id} has enemies on the map, so it needs an enemy_ai_profile")
        elif record_id.startswith("mission_") and isinstance(record.get("enemy_ai_profile"), dict):
            label = f"{record_id}.enemy_ai_profile"
            errors.extend(f"{source}: {error}" for error in _profile_errors(label, record, record["enemy_ai_profile"], records))
    return errors
