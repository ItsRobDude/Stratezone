#!/usr/bin/env python3
"""Validate Stratezone prototype content data."""

from __future__ import annotations

import json
import math
import re
import sys
from pathlib import Path
from typing import Any


sys.path.insert(0, str(Path(__file__).resolve().parent))
from combat_rules_checks import validate_combat_rules  # noqa: E402
from map_shape_checks import validate_map_shapes  # noqa: E402
from enemy_ai_rules import is_count, is_number, validate_enemy_ai  # noqa: E402

ROOT = Path(__file__).resolve().parents[1]
DATA_ROOT = ROOT / "game" / "data"
I18N_ROOT = DATA_ROOT / "i18n"
ID_PATTERN = re.compile(r"^[a-z0-9]+(?:_[a-z0-9]+)*$")
MAX_COLLISION_RADIUS = 2.5
# The game reads these as whole numbers, wherever they stand. It cannot load 1.5, 2.0, true or null there.
WHOLE_NUMBER_FIELDS = {
    "amount",
    "cost",
    "count",
    "enemy_attack_group_size",
    "health",
    "max_central_well_rebuilds",
    "max_fire_count",
    "max_patrol_dispatches",
    "patrol_group_size",
    "random_seed",
    "required_grunt_count",
}
REFERENCE_KEY_PATTERN = re.compile(r".*_ids?$")
REQUIRED_I18N_KEYS = {
    "mission.objective.establish_outpost",
    "mission.objective.eliminate_enemy_force",
    "mission.objective.destroy_enemy_colony_hub",
    "mission.won.enemy_force_eliminated",
    "mission.won.enemy_colony_hub_destroyed",
    "mission.lost.commander_killed",
    "sim.need_materials",
    "sim.placement.blocked_by_building",
    "sim.placement.extractor_requires_well",
    "sim.placement.resource_well_reserved",
    "sim.placement.requires_adjacent_building",
    "sim.placement.requires_powered_support",
    "sim.placement.too_far_from_hub",
    "ui.placement.blocked_unexplored",
    "sim.placement.colony_hub_exists",
    "sim.placement.requires_colony_hub",
    "sim.placement.blocked_by_terrain",
    "sim.placement.too_steep",
    "sim.placement.blocked_by_energy_wall",
    "sim.placement.requires_buildable_clearing",
    "sim.placement.legal",
    "sim.placement.placed",
    "sim.upgrade.upgraded",
    "sim.upgrade.select_live_friendly",
    "sim.upgrade.invalid_target",
    "sim.upgrade.unpowered",
    "sim.upgrade.can_upgrade",
    "sim.barracks_upgrade.started",
    "sim.barracks_upgrade.can_start",
    "sim.barracks_upgrade.already_complete",
    "sim.barracks_upgrade.in_progress",
    "sim.barracks_upgrade.requires_barracks",
    "sim.barracks_upgrade.requires_colony_hub",
    "sim.barracks_upgrade.requires_powered_barracks",
    "sim.barracks_upgrade.requires_grunts",
    "sim.barracks_upgrade.queue_busy",
    "sim.production.queued",
    "sim.production.not_trainable",
    "sim.production.queue_busy",
    "sim.production.requires_live_building",
    "sim.production.producer_unpowered",
    "sim.production.requires_powered_addon",
    "sim.production.producer_upgrading",
    "sim.production.requires_barracks_upgrade",
    "sim.production.can_train",
    "sim.repair.requires_bridge",
    "sim.repair.bridge_not_damaged",
    "sim.repair.bridge_started",
    "sim.event.construction_complete",
    "sim.event.training_complete",
    "sim.event.barracks_upgrade_complete",
    "sim.event.bridge_collapsed",
    "sim.event.bridge_repair_complete",
    "ui.action.initial_hint",
    "ui.action.select_barracks_before_training",
    "ui.action.select_barracks_before_retrofit",
    "ui.action.select_tower_before_upgrading",
    "ui.action.command_unavailable_mission",
    "ui.action.ui_scale_set",
    "ui.action.select_grunt_before_building",
    "ui.action.placing_building",
    "ui.action.placement_cancelled",
    "ui.action.selected_unit",
    "ui.action.selected_building",
    "ui.action.no_selectable",
    "ui.action.selected_units",
    "ui.action.no_units_in_box",
    "ui.action.no_unit_selected",
    "ui.action.units_attacking_unit",
    "ui.action.units_attacking_building",
    "ui.action.units_attacking_bridge",
    "ui.action.selected_units_cannot_attack",
    "ui.action.moving_units",
    "ui.action.debug_commander_killed",
    "ui.action.debug_commander_missing",
    "ui.action.debug_mission_loaded",
    "ui.action.mission_restarted",
    "ui.action.quit_requested",
    "ui.action.units_repairing_bridge",
    "ui.hud.build_line",
    "ui.hud.placing_line",
    "ui.hud.status_line",
    "ui.hud.mission_line",
    "ui.hud.briefing_line",
    "ui.hud.tactical_line",
    "ui.hud.callout_line",
    "ui.hud.commander_line",
    "ui.hud.commander_missing_line",
    "ui.hud.commander_must_survive",
    "ui.tooltip.commander.must_survive",
    "ui.hud.commander_alive_status",
    "ui.hud.commander_destroyed_status",
    "ui.hud.alert_line",
    "ui.hud.scale_line",
    "ui.selection.units_with_builders",
    "ui.selection.units_combat",
    "ui.selection.no_selection_training_hint",
    "ui.selection.barracks",
    "ui.selection.defense_tower",
    "ui.selection.building",
    "ui.command.place_building",
    "ui.command.requires_grunt",
    "ui.command.guardian_retrofit_label",
    "ui.command.unit_selection_title",
    "ui.command.grunt_selection_hint",
    "ui.command.combat_selection_hint",
    "ui.command.barracks_hint",
    "ui.command.defense_tower_hint",
    "ui.command.no_direct_commands",
    "ui.command.no_selection_title",
    "ui.command.no_selection_hint",
    "ui.action_bar.progress_seconds",
    "ui.detail.barracks_upgrade",
    "ui.mission_result.won_title",
    "ui.mission_result.lost_title",
    "ui.mission_result.retry_hint",
    "ui.mission_result.controls_hint",
    "ui.alert.none",
    "ui.alert.enemy_units_spotted",
    "ui.alert.enemy_structures_spotted",
    "ui.alert.base_under_attack",
    "ui.alert.extractor_under_attack",
    "ui.alert.building_under_attack",
    "ui.alert.unit_under_attack",
    "ui.alert.power_offline",
    "ui.unit.status.blocked_prefix",
    "ui.building.destroyed_suffix",
}


def load_records() -> tuple[dict[str, dict[str, Any]], list[str]]:
    records: dict[str, dict[str, Any]] = {}
    errors: list[str] = []

    for path in sorted(DATA_ROOT.rglob("*.json")):
        if I18N_ROOT in path.parents:
            continue

        try:
            payload = json.loads(path.read_text(encoding="utf-8"))
        except json.JSONDecodeError as exc:
            errors.append(f"{path}: invalid JSON: {exc}")
            continue

        items = payload.get("records")
        if not isinstance(items, list):
            errors.append(f"{path}: expected top-level 'records' array")
            continue

        for index, item in enumerate(items):
            if not isinstance(item, dict):
                errors.append(f"{path}: record {index} is not an object")
                continue

            record_id = item.get("id")
            if not isinstance(record_id, str) or not record_id:
                errors.append(f"{path}: record {index} has missing or invalid id")
                continue

            if not ID_PATTERN.match(record_id):
                errors.append(f"{path}: id '{record_id}' is not lowercase snake_case")

            if record_id in records:
                errors.append(f"{path}: duplicate id '{record_id}'")
            else:
                item["_source_path"] = str(path.relative_to(ROOT))
                records[record_id] = item

    return records, errors


def iter_references(value: Any, parent_key: str = ""):
    if isinstance(value, dict):
        for key, child in value.items():
            yield from iter_references(child, key)
    elif isinstance(value, list):
        for child in value:
            yield from iter_references(child, parent_key)
    elif isinstance(value, str):
        if REFERENCE_KEY_PATTERN.match(parent_key) or parent_key in {
            "content_id",
            "faction_id",
            "resource_id",
            "unit_id",
            "map_id",
            "ai_profile_id",
            "starts_claimed_by",
            "resource_wells",
            "objectives",
        }:
            yield parent_key, value


def collect_map_object_ids(records: dict[str, dict[str, Any]]) -> set[str]:
    ids: set[str] = set()
    for record in records.values():
        map_objects = record.get("map_objects")
        if not isinstance(map_objects, list):
            continue
        for item in map_objects:
            if isinstance(item, dict) and isinstance(item.get("id"), str):
                ids.add(item["id"])
    return ids


def validate_references(records: dict[str, dict[str, Any]]) -> list[str]:
    errors: list[str] = []
    allowed_external_prefixes = ("ai_profile_",)
    map_object_ids = collect_map_object_ids(records)

    for record_id, record in records.items():
        for key, target in iter_references(record):
            if target in records:
                continue
            if key in {"object_id", "central_island_attack_via_bridge_id"} and target in map_object_ids:
                continue
            if target.startswith(allowed_external_prefixes):
                continue
            errors.append(
                f"{record['_source_path']}: {record_id}.{key} references missing id '{target}'"
            )

    return errors


def validate_required_first_landing(records: dict[str, dict[str, Any]]) -> list[str]:
    required_ids = {
        "mission_first_landing",
        "faction_player_expedition",
        "faction_private_military",
        "unit_grunt",
        "unit_cadet",
        "unit_rifleman",
        "unit_guardian",
        "unit_rover",
        "unit_commander",
        "unit_medium_tank",
        "unit_tank",
        "building_colony_hub",
        "building_barracks",
        "building_vehicle_bay",
        "building_power_plant",
        "building_pylon",
        "building_extractor_refinery",
        "building_med_hall",
        "building_logistics_repair_pad",
        "building_defense_tower",
        "building_artillery_battery",
        "barracks_upgrade_guardian_retrofit",
        "resource_materials",
    }
    missing = sorted(required_ids - set(records))
    return [f"missing required prototype id '{record_id}'" for record_id in missing]


def validate_no_separate_weapon_layer(records: dict[str, dict[str, Any]]) -> list[str]:
    errors: list[str] = []
    for record_id, record in records.items():
        if "weapon_ids" in record:
            errors.append(
                f"{record['_source_path']}: {record_id} uses weapon_ids; attack stats belong on the unit/building record"
            )
        if record_id.startswith("weapon_"):
            errors.append(
                f"{record['_source_path']}: {record_id} uses a separate weapon record; use direct attack stats instead"
            )
    return errors


def validate_unit_and_building_combat_fields(records: dict[str, dict[str, Any]]) -> list[str]:
    errors: list[str] = []
    shared_fields = {
        "health",
        "damage_resistances",
        "movement_speed",
        "sight_range",
        "attack_damage",
        "attack_range",
        "attack_cooldown",
        "damage_type",
        "area_radius",
        "friendly_fire",
        "target_filters",
    }
    building_fields = {
        "build_time_seconds",
        "health",
        "damage_resistances",
        "attack_damage",
        "attack_range",
        "attack_cooldown",
        "damage_type",
        "area_radius",
        "friendly_fire",
        "target_filters",
    }

    # Weapons only hurt units whose tags match their target filters. No filters at all means any unit,
    # as in CombatResolver.MatchesUnitFilters. Missions and objectives have filters too, but those do not shoot.
    weapons = [
        set(record.get("target_filters") or [])
        for record_id, record in records.items()
        if record_id.startswith(("unit_", "building_")) and is_number(record.get("attack_damage")) and record["attack_damage"] > 0
    ]
    for record_id, record in records.items():
        if record_id.startswith("unit_"):
            if not any(not targets or targets.intersection(record.get("tags") or []) for targets in weapons):
                errors.append(f"{record['_source_path']}: {record_id} has no tag that any weapon can target")
            required = shared_fields | {"train_time_seconds"}
            missing = sorted(field for field in required if field not in record)
            for field in missing:
                errors.append(f"{record['_source_path']}: {record_id} missing unit field '{field}'")
            train_time = record.get("train_time_seconds")
            if is_number(train_time) and train_time < 0:
                errors.append(f"{record['_source_path']}: {record_id} has negative train_time_seconds")
            # The navigation grid tracks clearance up to 64 px (about 2.67 content units).
            radius = record.get("collision_radius")
            if not is_number(radius) or not 0 < radius <= MAX_COLLISION_RADIUS:
                errors.append(
                    f"{record['_source_path']}: {record_id}.collision_radius must be a number in (0, {MAX_COLLISION_RADIUS}]"
                )

            elif "spawn_radius" in record:
                spawn = record["spawn_radius"]
                if not is_number(spawn) or not radius <= spawn <= 2.6:
                    errors.append(f"{record['_source_path']}: {record_id}.spawn_radius must be between collision_radius and 2.6")

        if record_id.startswith("building_"):
            missing = sorted(field for field in building_fields if field not in record)
            for field in missing:
                errors.append(f"{record['_source_path']}: {record_id} missing building field '{field}'")
            build_time = record.get("build_time_seconds")
            if build_time != 0:
                errors.append(
                    f"{record['_source_path']}: {record_id} build_time_seconds must be 0 for the first prototype"
                )

        resistances = record.get("damage_resistances")
        if record_id.startswith(("unit_", "building_")):
            if not isinstance(resistances, dict):
                errors.append(f"{record['_source_path']}: {record_id} damage_resistances must be an object")
                continue
            for damage_type in ("ballistic", "energy", "explosive", "crush"):
                value = resistances.get(damage_type)
                if not is_number(value):
                    errors.append(
                        f"{record['_source_path']}: {record_id} damage_resistances.{damage_type} must be numeric"
                    )

    return errors


def validate_mission_profiles(records: dict[str, dict[str, Any]]) -> list[str]:
    errors: list[str] = []
    allowed_start_patterns = {
        "deployed_base",
        "player_places_colony_hub",
        "partial_damaged_base",
        "no_base_force",
        "allotted_force",
    }
    numeric_fields = {
        "first_rebuild_delay_seconds",
        "first_central_well_rebuild_delay_seconds",
        "first_attack_delay_seconds",
        "first_patrol_delay_seconds",
        "patrol_interval_seconds",
        "rebuild_cooldown_seconds",
        "production_cooldown_seconds",
        "central_well_interest",
        "central_well_rebuild_cooldown_seconds",
        "pressure_slowdown_multiplier",
        "train_time_multiplier",
        "wall_guard_min_materials",
    }

    map_object_ids = collect_map_object_ids(records)

    for record_id, record in records.items():
        if not record_id.startswith("mission_"):
            continue

        start_pattern = record.get("start_pattern")
        if start_pattern not in allowed_start_patterns:
            errors.append(
                f"{record['_source_path']}: {record_id}.start_pattern must be one of {', '.join(sorted(allowed_start_patterns))}"
            )

        presentation = record.get("presentation")
        if isinstance(presentation, dict):
            marker_ids = {
                marker.get("id")
                for marker in record.get("mission_markers", [])
                if isinstance(marker, dict)
            }
            map_callouts = presentation.get("map_callouts")
            if map_callouts is not None:
                if not isinstance(map_callouts, list):
                    errors.append(f"{record['_source_path']}: {record_id}.presentation.map_callouts must be a list")
                else:
                    for index, callout in enumerate(map_callouts):
                        if not isinstance(callout, dict):
                            errors.append(f"{record['_source_path']}: {record_id}.presentation.map_callouts[{index}] must be an object")
                            continue
                        marker_id = callout.get("marker")
                        text_key = callout.get("text_key")
                        if marker_id not in marker_ids:
                            errors.append(
                                f"{record['_source_path']}: {record_id}.presentation.map_callouts[{index}] references missing mission marker '{marker_id}'"
                            )
                        if not isinstance(text_key, str) or not text_key:
                            errors.append(
                                f"{record['_source_path']}: {record_id}.presentation.map_callouts[{index}].text_key must be a localization key"
                            )

        profile = record.get("enemy_ai_profile")
        if profile is None:
            continue
        if not isinstance(profile, dict):
            errors.append(f"{record['_source_path']}: {record_id}.enemy_ai_profile must be an object")
            continue

        for field in numeric_fields:
            value = profile.get(field)
            if value is not None and (not is_number(value) or value < 0):
                errors.append(
                    f"{record['_source_path']}: {record_id}.enemy_ai_profile.{field} must be a non-negative number"
                )

        for marker_field in ("patrol_markers", "wall_guard_markers"):
            listed_markers = profile.get(marker_field)
            if listed_markers is None:
                continue
            if not isinstance(listed_markers, list) or not all(isinstance(marker_id, str) and marker_id for marker_id in listed_markers):
                errors.append(
                    f"{record['_source_path']}: {record_id}.enemy_ai_profile.{marker_field} must be a list of marker id strings"
                )
            else:
                marker_ids = {
                    marker.get("id")
                    for marker in record.get("mission_markers", [])
                    if isinstance(marker, dict)
                }
                for marker_id in listed_markers:
                    if marker_id not in marker_ids:
                        errors.append(
                            f"{record['_source_path']}: {record_id}.enemy_ai_profile.{marker_field} references missing mission marker '{marker_id}'"
                        )

        bridge_id = profile.get("central_island_attack_via_bridge_id")
        if bridge_id is not None and bridge_id not in map_object_ids:
            errors.append(
                f"{record['_source_path']}: {record_id}.enemy_ai_profile.central_island_attack_via_bridge_id references missing map object '{bridge_id}'"
            )

    return errors


def i18n_key_for_record(record_id: str) -> str:
    prefix = record_id.split("_", 1)[0]
    return f"{prefix}.{record_id}.name"


def validate_map_objects(records: dict[str, dict[str, Any]]) -> list[str]:
    errors: list[str] = []
    map_object_ids = collect_map_object_ids(records)

    for record_id, record in records.items():
        map_objects = record.get("map_objects")
        if map_objects is not None:
            if not isinstance(map_objects, list):
                errors.append(f"{record['_source_path']}: {record_id}.map_objects must be a list")
            else:
                for index, item in enumerate(map_objects):
                    if not isinstance(item, dict):
                        errors.append(f"{record['_source_path']}: {record_id}.map_objects[{index}] must be an object")
                        continue
                    object_id = item.get("id")
                    if not isinstance(object_id, str) or not ID_PATTERN.match(object_id):
                        errors.append(f"{record['_source_path']}: {record_id}.map_objects[{index}].id must be lowercase snake_case")
                    if item.get("object_type") != "bridge":
                        errors.append(f"{record['_source_path']}: {record_id}.map_objects[{index}].object_type must be bridge for the first pass")
                    if item.get("shape") not in {"rect", "circle"}:
                        errors.append(f"{record['_source_path']}: {record_id}.map_objects[{index}].shape must be rect or circle")
                    if not isinstance(item.get("center"), dict):
                        errors.append(f"{record['_source_path']}: {record_id}.map_objects[{index}].center must be an object")
                    if item.get("shape") == "rect" and not isinstance(item.get("size"), dict):
                        errors.append(f"{record['_source_path']}: {record_id}.map_objects[{index}].size must be an object for rect objects")
                    if item.get("shape") == "circle" and not is_number(item.get("radius")):
                        errors.append(f"{record['_source_path']}: {record_id}.map_objects[{index}].radius must be numeric for circle objects")
                    if not is_number(item.get("max_health")) or item["max_health"] <= 0:
                        errors.append(f"{record['_source_path']}: {record_id}.map_objects[{index}].max_health must be positive")

        overrides = record.get("mission_object_overrides")
        if overrides is None:
            continue
        if not isinstance(overrides, list):
            errors.append(f"{record['_source_path']}: {record_id}.mission_object_overrides must be a list")
            continue
        for index, item in enumerate(overrides):
            if not isinstance(item, dict):
                errors.append(f"{record['_source_path']}: {record_id}.mission_object_overrides[{index}] must be an object")
                continue
            object_id = item.get("object_id")
            if object_id not in map_object_ids:
                errors.append(f"{record['_source_path']}: {record_id}.mission_object_overrides[{index}] references missing map object '{object_id}'")
            percent = item.get("starting_health_percent")
            if not is_number(percent) or percent < 0 or percent > 1:
                errors.append(f"{record['_source_path']}: {record_id}.mission_object_overrides[{index}].starting_health_percent must be between 0 and 1")

    return errors


def validate_destroyed_reveals(records: dict[str, dict[str, Any]]) -> list[str]:
    errors: list[str] = []
    for record_id, record in records.items():
        if not record_id.startswith("building_"):
            continue

        reveal = record.get("destroyed_reveal")
        if reveal is None:
            continue
        if not isinstance(reveal, dict):
            errors.append(f"{record['_source_path']}: {record_id}.destroyed_reveal must be an object")
            continue

        unit_id = reveal.get("unit_id")
        if unit_id not in records or not str(unit_id).startswith("unit_"):
            errors.append(f"{record['_source_path']}: {record_id}.destroyed_reveal.unit_id references missing unit '{unit_id}'")

        count = reveal.get("count")
        if not is_count(count) or count == 0:
            errors.append(f"{record['_source_path']}: {record_id}.destroyed_reveal.count must be a positive integer")

        if not isinstance(reveal.get("occupant"), bool):
            errors.append(f"{record['_source_path']}: {record_id}.destroyed_reveal.occupant must be boolean")

    return errors


def validate_whole_numbers(records: dict[str, dict[str, Any]]) -> list[str]:
    errors: list[str] = []

    def walk(value: Any, where: str) -> None:
        if isinstance(value, list):
            for index, child in enumerate(value):
                walk(child, f"{where}[{index}]")
        elif isinstance(value, dict):
            for key, child in value.items():
                if key in WHOLE_NUMBER_FIELDS and not is_count(child):
                    errors.append(f"{where}.{key} must be a whole number, 0 or more, not {json.dumps(child)}")
                walk(child, f"{where}.{key}")

    for record_id, record in records.items():
        walk(record, f"{record['_source_path']}: {record_id}")
    return errors


def _vector(value: Any) -> tuple[float, float] | None:
    if not isinstance(value, dict):
        return None
    x, y = value.get("x"), value.get("y")
    if not is_number(x) or not is_number(y):
        return None
    return float(x), float(y)


def _footprint_part_errors(prefix: str, part: Any) -> tuple[list[str], list[tuple[float, float]] | None, tuple[float, float, float] | None]:
    """Return (errors, polygon points, circle) for one footprint part."""
    if not isinstance(part, dict):
        return [f"{prefix} must be an object"], None, None

    shape = part.get("shape")
    if shape == "rect":
        center, size = _vector(part.get("center")), _vector(part.get("size"))
        if center is None or size is None:
            return [f"{prefix} rect needs numeric center and size"], None, None
        if size[0] <= 0 or size[1] <= 0:
            return [f"{prefix} rect size must be positive"], None, None
        half_w, half_h = size[0] / 2, size[1] / 2
        cx, cy = center
        return [], [(cx - half_w, cy - half_h), (cx + half_w, cy - half_h), (cx + half_w, cy + half_h), (cx - half_w, cy + half_h)], None

    if shape == "circle":
        center, radius = _vector(part.get("center")), part.get("radius")
        if center is None or not is_number(radius) or radius <= 0:
            return [f"{prefix} circle needs a numeric center and positive radius"], None, None
        return [], None, (center[0], center[1], float(radius))

    if shape == "polygon":
        raw_points = part.get("points")
        points = [_vector(point) for point in raw_points] if isinstance(raw_points, list) else []
        if len(points) < 3 or any(point is None for point in points):
            return [f"{prefix} polygon needs at least three numeric points"], None, None
        crosses = []
        turning = 0.0
        for index, (ax, ay) in enumerate(points):
            bx, by = points[(index + 1) % len(points)]
            cx, cy = points[(index + 2) % len(points)]
            cross = (bx - ax) * (cy - by) - (by - ay) * (cx - bx)
            dot = (bx - ax) * (cx - bx) + (by - ay) * (cy - by)
            crosses.append(cross)
            turning += math.atan2(cross, dot)
        same_turn = all(c > 1e-6 for c in crosses) or all(c < -1e-6 for c in crosses)
        # Turning the same way at every corner still allows stars; a simple convex outline turns exactly once.
        if not same_turn or abs(abs(turning) - 2 * math.pi) > 1e-6:
            return [f"{prefix} polygon must be strictly convex and non-self-intersecting, with no repeated or collinear points"], None, None
        return [], points, None

    return [f"{prefix}.shape must be rect, circle or polygon"], None, None


def _point_in_convex(point: tuple[float, float], polygon: list[tuple[float, float]]) -> bool:
    signs = set()
    for index, (ax, ay) in enumerate(polygon):
        bx, by = polygon[(index + 1) % len(polygon)]
        cross = (bx - ax) * (point[1] - ay) - (by - ay) * (point[0] - ax)
        if abs(cross) > 1e-9:
            signs.add(cross > 0)
    return len(signs) <= 1


def validate_building_footprints(records: dict[str, dict[str, Any]]) -> list[str]:
    """Buildings block by their real outline: convex polygons and circles plus a small uniform buffer."""
    errors: list[str] = []
    buffers: dict[float, list[str]] = {}

    for record_id, record in records.items():
        if not record_id.startswith("building_"):
            continue
        source = record["_source_path"]

        if "footprint_radius" in record:
            errors.append(f"{source}: {record_id}.footprint_radius is retired; use footprint parts")

        buffer = record.get("placement_buffer")
        if not is_number(buffer) or buffer <= 0:
            errors.append(f"{source}: {record_id}.placement_buffer must be a positive number")
        else:
            buffers.setdefault(float(buffer), []).append(record_id)

        footprint = record.get("footprint")
        if not isinstance(footprint, list) or not footprint:
            errors.append(f"{source}: {record_id}.footprint must be a non-empty list of shape parts")
            continue

        covers_origin = False
        for index, part in enumerate(footprint):
            part_errors, polygon, circle = _footprint_part_errors(f"{source}: {record_id}.footprint[{index}]", part)
            errors.extend(part_errors)
            if polygon is not None and _point_in_convex((0.0, 0.0), polygon):
                covers_origin = True
            if circle is not None and (circle[0] ** 2 + circle[1] ** 2) ** 0.5 <= circle[2]:
                covers_origin = True
        if not covers_origin and not any(error.startswith(f"{source}: {record_id}.footprint[") for error in errors):
            errors.append(f"{source}: {record_id}.footprint must cover the building origin")

        base_id = record.get("upgrade_from_building_id")
        if isinstance(base_id, str) and base_id in records and records[base_id].get("footprint") != footprint:
            errors.append(f"{source}: {record_id} upgrades in place, so its footprint must match {base_id}")

    if len(buffers) > 1:
        summary = ", ".join(f"{value:g}: {', '.join(sorted(ids))}" for value, ids in sorted(buffers.items()))
        errors.append(f"building placement_buffer must be uniform across buildings ({summary})")

    return errors


def validate_building_exit_points(records: dict[str, dict[str, Any]]) -> list[str]:
    """Spawn locations have a finite authored door outside every footprint part."""
    errors: list[str] = []
    for record_id, record in records.items():
        if not record_id.startswith("building_"):
            continue
        prefix = f"{record['_source_path']}: {record_id}.exit_point"
        value = record.get("exit_point")
        spawns = record.get("provides_spawn_location")
        if not isinstance(spawns, bool):
            errors.append(f"{record['_source_path']}: {record_id}.provides_spawn_location must be boolean")
            continue
        if not spawns:
            if value is not None:
                errors.append(f"{prefix} requires provides_spawn_location")
            continue

        point = _vector(value)
        if point is None or not all(math.isfinite(coordinate) and abs(coordinate) <= 3.402823466e38 for coordinate in point):
            errors.append(f"{prefix} must be a finite numeric x/y object for a spawning building")
            continue
        footprint = record.get("footprint")
        if not isinstance(footprint, list):
            continue  # Footprint validation reports the malformed outline.
        for part in footprint:
            _, polygon, circle = _footprint_part_errors(prefix, part)
            inside = polygon is not None and _point_in_convex(point, polygon)
            if circle is not None:
                inside = math.hypot(point[0] - circle[0], point[1] - circle[1]) <= circle[2]
            if inside:
                errors.append(f"{prefix} must be outside every footprint part, including its boundary")
                break
    return errors


def validate_i18n(records: dict[str, dict[str, Any]]) -> list[str]:
    errors: list[str] = []
    path = I18N_ROOT / "en.json"
    if not path.exists():
        return [f"missing localization file '{path.relative_to(ROOT)}'"]

    try:
        payload = json.loads(path.read_text(encoding="utf-8"))
    except json.JSONDecodeError as exc:
        return [f"{path.relative_to(ROOT)}: invalid JSON: {exc}"]

    strings = payload.get("strings")
    if not isinstance(strings, dict):
        return [f"{path.relative_to(ROOT)}: expected top-level 'strings' object"]

    required_keys = set(REQUIRED_I18N_KEYS)
    for record_id, record in records.items():
        if isinstance(record.get("display_name"), str):
            required_keys.add(i18n_key_for_record(record_id))
            if record_id.startswith(("unit_", "building_")):
                required_keys.add(i18n_short_key_for_record(record_id))
        presentation = record.get("presentation")
        if record_id.startswith("mission_") and isinstance(presentation, dict):
            for key_name, key_value in presentation.items():
                if key_name.endswith("_key") and isinstance(key_value, str) and key_value:
                    required_keys.add(key_value)
            map_callouts = presentation.get("map_callouts")
            if isinstance(map_callouts, list):
                for callout in map_callouts:
                    if isinstance(callout, dict):
                        text_key = callout.get("text_key")
                        if isinstance(text_key, str) and text_key:
                            required_keys.add(text_key)

    for key in sorted(required_keys):
        value = strings.get(key)
        if not isinstance(value, str) or not value:
            errors.append(f"{path.relative_to(ROOT)}: missing localization key '{key}'")

    return errors


def i18n_short_key_for_record(record_id: str) -> str:
    prefix = record_id.split("_", 1)[0]
    return f"{prefix}.{record_id}.short_name"


def main() -> int:
    if not DATA_ROOT.exists():
        print(f"Missing data directory: {DATA_ROOT}", file=sys.stderr)
        return 1

    records, errors = load_records()
    errors.extend(validate_references(records))
    errors.extend(validate_required_first_landing(records))
    errors.extend(validate_no_separate_weapon_layer(records))
    errors.extend(validate_unit_and_building_combat_fields(records))
    errors.extend(validate_mission_profiles(records))
    errors.extend(validate_enemy_ai(records))
    errors.extend(validate_combat_rules(records))
    errors.extend(validate_map_shapes(records))
    errors.extend(validate_whole_numbers(records))
    errors.extend(validate_map_objects(records))
    errors.extend(validate_destroyed_reveals(records))
    errors.extend(validate_building_footprints(records))
    errors.extend(validate_building_exit_points(records))
    errors.extend(validate_i18n(records))

    if errors:
        print("Content validation failed:")
        for error in errors:
            print(f"- {error}")
        return 1

    print(f"Content validation passed: {len(records)} records.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
