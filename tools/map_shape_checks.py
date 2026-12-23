"""Rules for the shape of the land: region outlines, raised ground, roads and how steep a slope may be.

MapDefinition.cs and HeightShapeDefinition.cs read the same fields. docs/content-data-spec.md explains them.
"""

from __future__ import annotations

import math
from typing import Any

from enemy_ai_rules import is_number

RULES_ID = "elevation_rules_default"
# One content unit (a meter) is this many map units.
UNITS_PER_METER = 24
HEIGHT_FIELDS = {"hill": ("height",), "plateau": ("height", "falloff"), "ridge": ("width", "falloff")}


def validate_map_shapes(records: dict[str, dict[str, Any]]) -> list[str]:
    rules = records.get(RULES_ID)
    if rules is None:
        return [f"data/maps/elevation_rules.json: missing {RULES_ID}"]
    errors = []
    for field in ("max_walkable_slope_degrees", "max_building_slope_degrees"):
        if not is_number(rules.get(field)) or not 0 < rules[field] < 90:
            errors.append(f"{rules['_source_path']}: {RULES_ID}.{field} must be between 0 and 90")
    if errors:
        return errors

    for record_id, record in records.items():
        if not record_id.startswith("map_"):
            continue
        source = f"{record['_source_path']}: {record_id}"
        for region in _objects(record, "terrain_regions"):
            errors.extend(f"{source} region {region.get('id')} {problem}" for problem in _region_problems(region))
        for shape in _objects(record, "height_shapes"):
            errors.extend(f"{source} height shape {shape.get('id')} {problem}" for problem in _height_problems(shape, rules))
        for road in _objects(record, "roads"):
            if not is_number(road.get("width")) or road["width"] <= 0 or len(_points(road.get("points")) or []) < 2:
                errors.append(f"{source} road {road.get('id')} needs a width and at least two points")
    return errors


def _objects(record: dict[str, Any], name: str) -> list[dict[str, Any]]:
    values = record.get(name, [])
    return [value for value in values if isinstance(value, dict)] if isinstance(values, list) else []


def _points(value: Any) -> list[tuple[float, float]] | None:
    if not isinstance(value, list):
        return None
    if not all(isinstance(point, dict) and is_number(point.get("x")) and is_number(point.get("y")) for point in value):
        return None
    return [(point["x"], point["y"]) for point in value]


def _region_problems(region: dict[str, Any]) -> list[str]:
    shape = region.get("shape")
    if shape == "rect":
        return [] if _points([region.get("size")]) else ["needs a size"]
    if shape == "circle":
        return [] if is_number(region.get("radius")) and region["radius"] > 0 else ["needs a radius"]
    if shape != "polygon":
        return ["must be a rect, circle or polygon"]
    if region.get("cover"):
        return ["cannot give cover, only a rect or circle can"]
    holes = region.get("holes", [])
    if not isinstance(holes, list):
        return ["holes must be a list of outlines"]
    return [problem for ring in [region.get("points"), *holes] for problem in _ring_problems(ring)]


def _ring_problems(ring: Any) -> list[str]:
    points = _points(ring)
    if points is None or len(points) < 3:
        return ["needs at least three points in every outline"]
    edges = [(points[index], points[(index + 1) % len(points)]) for index in range(len(points))]
    for first in range(len(edges)):
        for second in range(first + 2, len(edges)):
            if (second + 1) % len(edges) != first and _cross(*edges[first], *edges[second]):
                return [f"has an outline that crosses itself near {edges[first][0]}"]
    return []


def _cross(a: tuple, b: tuple, c: tuple, d: tuple) -> bool:
    def side(p: tuple, q: tuple, r: tuple) -> float:
        return (q[0] - p[0]) * (r[1] - p[1]) - (q[1] - p[1]) * (r[0] - p[0])

    return side(a, b, c) * side(a, b, d) < 0 and side(c, d, a) * side(c, d, b) < 0


def _height_problems(shape: dict[str, Any], rules: dict[str, Any]) -> list[str]:
    kind = shape.get("kind")
    if kind not in HEIGHT_FIELDS:
        return [f"kind must be one of {', '.join(sorted(HEIGHT_FIELDS))}"]
    problems = [f"needs a positive {field}" for field in HEIGHT_FIELDS[kind] if not is_number(shape.get(field)) or shape[field] <= 0]
    if kind == "hill":
        radius = _points([shape.get("radius")])
        if not _points([shape.get("center")]) or not radius or min(radius[0]) <= 0:
            problems.append("needs a center and a radius")
        return problems
    if kind == "plateau":
        return problems + _ring_problems(shape.get("points"))

    points = _points(shape.get("points"))
    if points is None or len(points) < 2 or not all(is_number(point.get("height")) and point["height"] >= 0 for point in shape["points"]):
        return [*problems, "needs at least two points with a height"]
    steepest = math.tan(math.radians(rules["max_walkable_slope_degrees"]))
    for index in range(1, len(points)):
        climb = abs(shape["points"][index]["height"] - shape["points"][index - 1]["height"])
        across = math.dist(points[index], points[index - 1]) / UNITS_PER_METER
        if climb > across * steepest:
            problems.append(f"climbs too steeply to walk between points {index} and {index + 1}")
    return problems
