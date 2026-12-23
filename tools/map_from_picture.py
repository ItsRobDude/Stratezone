"""Turn a reference picture into map shapes.

    python tools/map_from_picture.py art/maps/wells_at_the_ridge/layout.json            preview only
    python tools/map_from_picture.py art/maps/wells_at_the_ridge/layout.json --write    also update maps.json

The layout file says which picture belongs to which map, how pixels become map units, and which water to trace.
The tool finds the shoreline by color and writes it as one polygon. Everything else (cliffs, ramps, roads) is placed
by hand in maps.json. The preview draws all of it over the picture with a map-unit grid, so it can be checked.
maps.json stays the truth: only the water region named in the layout file is ever replaced.
"""
from __future__ import annotations

import argparse
import json
import re
from pathlib import Path
from typing import Any

import numpy as np
from PIL import Image, ImageDraw, ImageFont
from scipy import ndimage
from skimage import measure

ROOT = Path(__file__).resolve().parents[1]
MAPS = ROOT / "game/data/maps/maps.json"


class Layout:
    def __init__(self, path: Path):
        data = json.loads(path.read_text(encoding="utf-8"))
        self.map_id: str = data["map_id"]
        self.picture = Image.open(path.parent / data["picture"]).convert("RGB")
        self.origin = np.array(data["origin_pixel"], float)
        self.scale = np.array(data["units_per_pixel"], float)
        self.water: dict[str, Any] = data["water"]

    def to_map(self, pixels: np.ndarray) -> np.ndarray:
        return (np.asarray(pixels, float) - self.origin) * self.scale

    def to_pixel(self, points: np.ndarray) -> np.ndarray:
        return np.asarray(points, float) / self.scale + self.origin


def water_mask(layout: Layout) -> np.ndarray:
    """The body of water under the seed pixel. Small rocks in it count as water, big islands don't."""
    red, green, blue = np.moveaxis(np.asarray(layout.picture, float), 2, 0)
    wet = (blue > red + 22) & (blue > green - 14)
    # A bridge hides the water below it, so say where the bridges are.
    for left, top, right, bottom in layout.water.get("bridge_pixels", []):
        wet[top:bottom, left:right] = True
    wet = ndimage.binary_closing(ndimage.binary_opening(wet, iterations=2), iterations=4)
    # A long thin inlet looks like a mistake on the map.
    reach = np.arange(-layout.water["narrowest_inlet_pixels"] // 2, layout.water["narrowest_inlet_pixels"] // 2 + 1)
    wet = ndimage.binary_opening(wet, structure=reach[:, None] ** 2 + reach[None, :] ** 2 <= reach[-1] ** 2)
    labels, _ = ndimage.label(wet)
    x, y = layout.water["seed_pixel"]
    if labels[y, x] == 0:
        raise SystemExit(f"No water found at pixel {x}, {y}.")
    lake = labels == labels[y, x]
    dry, count = ndimage.label(~lake)
    sizes = ndimage.sum_labels(np.ones_like(dry), dry, range(1, count + 1))
    for index, size in enumerate(sizes, start=1):
        if size < layout.water["smallest_island_pixels"]:
            lake |= dry == index
    # Round off the pixel steps before looking for the outline.
    return ndimage.gaussian_filter(lake.astype(float), layout.water.get("smoothing", 4)) > 0.5


def rings(layout: Layout, mask: np.ndarray) -> list[np.ndarray]:
    """Shorelines in map units, the outer one first."""
    padded = np.pad(mask.astype(float), 1)
    found = [np.flip(contour, 1) - 1 for contour in measure.find_contours(padded, 0.5)]
    simple = [measure.approximate_polygon(ring, layout.water["detail_pixels"])[:-1] for ring in found]
    simple = [layout.to_map(ring) for ring in simple if len(ring) > 3]
    return sorted(simple, key=lambda ring: -np.ptp(ring[:, 0]) * np.ptp(ring[:, 1]))


def house_style(value: Any, indent: int) -> str:
    """maps.json keeps points and other small objects on one line."""
    pad = " " * indent
    if isinstance(value, dict):
        if set(value) <= {"x", "y", "height"}:
            return "{ " + ", ".join(f'"{key}": {json.dumps(child)}' for key, child in value.items()) + " }"
        body = ",\n".join(f'{pad}  "{key}": {house_style(child, indent + 2)}' for key, child in value.items())
        return "{\n" + body + "\n" + pad + "}"
    if isinstance(value, list) and value and isinstance(value[0], dict) and set(value[0]) <= {"x", "y", "height"}:
        items = [house_style(child, 0) for child in value]
        rows = [", ".join(items[start:start + 5]) for start in range(0, len(items), 5)]
        return "[\n" + ",\n".join(f"{pad}  {row}" for row in rows) + "\n" + pad + "]"
    if isinstance(value, list) and value and isinstance(value[0], list):
        return "[\n" + ",\n".join(f"{pad}  {house_style(child, indent + 2)}" for child in value) + "\n" + pad + "]"
    return json.dumps(value)


def replace_region(text: str, region_id: str, change: dict[str, Any]) -> str:
    spot = re.search(rf'"id":\s*"{re.escape(region_id)}"', text)
    if not spot:
        raise SystemExit(f"maps.json has no region called {region_id}. Add it first, then trace.")
    start = text.rindex("{", 0, spot.start())
    region, length = json.JSONDecoder().raw_decode(text[start:])
    region.update(change)
    indent = start - text.rindex("\n", 0, start) - 1
    return text[:start] + house_style(region, indent) + text[start + length:]


def points(ring: np.ndarray, center: np.ndarray) -> list[dict[str, int]]:
    return [{"x": int(round(x)), "y": int(round(y))} for x, y in ring - center]


def draw_preview(layout: Layout, record: dict[str, Any], path: Path) -> None:
    bounds = record["playable_bounds"]
    low = layout.to_pixel([bounds["min_x"], bounds["min_y"]])
    high = layout.to_pixel([bounds["max_x"], bounds["max_y"]])
    size = np.ceil(high - low).astype(int)
    canvas = Image.new("RGB", tuple(size), (54, 62, 44))
    canvas.paste(layout.picture, tuple(np.round(-low).astype(int)))
    canvas = Image.blend(canvas, Image.new("RGB", canvas.size, (0, 0, 0)), 0.25)
    pen = ImageDraw.Draw(canvas, "RGBA")
    font = ImageFont.load_default(15)

    def place(value: dict[str, float]) -> np.ndarray:
        return np.array([value["x"], value["y"]], float)

    def line(ring: list[np.ndarray], color: tuple[int, ...], width: int, closed: bool) -> None:
        spots = [tuple(layout.to_pixel(point) - low) for point in ring]
        pen.line(spots + spots[:1] if closed else spots, fill=color, width=width, joint="curve")

    for x in range(int(np.ceil(bounds["min_x"] / 200)) * 200, int(bounds["max_x"]) + 1, 200):
        line([np.array([x, bounds["min_y"]]), np.array([x, bounds["max_y"]])], (255, 255, 255, 45), 1, False)
        pen.text(tuple(layout.to_pixel([x, bounds["min_y"]]) - low + 3), str(x), font=font, fill="white")
    for y in range(int(np.ceil(bounds["min_y"] / 200)) * 200, int(bounds["max_y"]) + 1, 200):
        line([np.array([bounds["min_x"], y]), np.array([bounds["max_x"], y])], (255, 255, 255, 45), 1, False)
        pen.text(tuple(layout.to_pixel([bounds["min_x"], y]) - low + 3), str(y), font=font, fill="white")

    for road in record.get("roads", []):
        line([place(point) for point in road["points"]], (255, 190, 70, 230), 5, False)
    for shape in record.get("height_shapes", []):
        if shape["kind"] == "hill":
            spread = np.linspace(0, 2 * np.pi, 48, endpoint=False)
            ring = place(shape["center"]) + np.stack([np.cos(spread), np.sin(spread)], 1) * place(shape["radius"])
            line(list(ring), (190, 255, 120, 255), 3, True)
        else:
            line([place(point) for point in shape["points"]], (190, 255, 120, 255), 3, shape["kind"] == "plateau")
    for item in record.get("terrain_regions", []) + record.get("map_objects", []):
        solid = item.get("blocks_movement") or "object_type" in item
        color = (255, 90, 80, 255) if solid else (120, 200, 255, 110)
        center = place(item["center"])
        if item["shape"] == "polygon":
            for ring in [item["points"], *item.get("holes", [])]:
                line([center + place(point) for point in ring], color, 3, True)
        elif item["shape"] == "rect":
            half = place(item["size"]) / 2
            line([center + half * corner for corner in ([-1, -1], [1, -1], [1, 1], [-1, 1])], color, 2, True)
        else:
            spread = np.linspace(0, 2 * np.pi, 48, endpoint=False)
            line(list(center + np.stack([np.cos(spread), np.sin(spread)], 1) * item["radius"]), color, 2, True)
    path.parent.mkdir(parents=True, exist_ok=True)
    canvas.save(path)


def main() -> None:
    parser = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    parser.add_argument("layout", type=Path)
    parser.add_argument("--write", action="store_true", help="put the traced shoreline into maps.json")
    options = parser.parse_args()
    layout = Layout(options.layout)

    outer, *islands = rings(layout, water_mask(layout))
    center = np.round((outer.min(0) + outer.max(0)) / 2)
    print(f"Shoreline: {len(outer)} points, islands: {[len(ring) for ring in islands]}")
    text = MAPS.read_text(encoding="utf-8")
    text = replace_region(text, layout.water["region_id"], {
        "shape": "polygon",
        "center": {"x": int(center[0]), "y": int(center[1])},
        "points": points(outer, center),
        "holes": [points(ring, center) for ring in islands],
    })
    record = next(item for item in json.loads(text)["records"] if item["id"] == layout.map_id)
    if options.write:
        MAPS.write_text(text, encoding="utf-8", newline="\n")
        print(f"Updated {layout.water['region_id']} in {MAPS.relative_to(ROOT)}")
    preview = ROOT / "artifacts/maps" / layout.map_id / "over_picture.png"
    draw_preview(layout, record, preview)
    print(f"Preview: {preview.relative_to(ROOT)}")


if __name__ == "__main__":
    main()
