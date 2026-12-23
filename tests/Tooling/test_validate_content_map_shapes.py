"""Land that would load wrongly, or a cliff road nobody could walk, is rejected."""

from __future__ import annotations

import copy
import importlib.util
from pathlib import Path
import unittest


ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location("validate_content", ROOT / "tools/validate_content.py")
VALIDATOR = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(VALIDATOR)
MAP = "map_wells_at_the_ridge_greybox"


class MapShapeValidationTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.records, errors = VALIDATOR.load_records()
        if errors:
            raise AssertionError(f"content failed to load: {errors}")

    def find(self, records, group: str, item_id: str):
        return next(item for item in records[MAP][group] if item["id"] == item_id)

    def assert_rejected(self, group: str, item_id: str, change, words: str):
        records = copy.deepcopy(self.records)
        change(self.find(records, group, item_id))
        errors = VALIDATOR.validate_map_shapes(records)
        self.assertTrue(any(words in error for error in errors), errors)

    def test_the_shipped_maps_pass(self):
        self.assertEqual([], VALIDATOR.validate_map_shapes(self.records))

    def test_a_shoreline_that_crosses_itself(self):
        def twist(lake):
            lake["points"] = [{"x": 0, "y": 0}, {"x": 9, "y": 9}, {"x": 9, "y": 0}, {"x": 0, "y": 9}]
        self.assert_rejected("terrain_regions", "island_lake", twist, "crosses itself")

    def test_an_outline_without_enough_points(self):
        self.assert_rejected("terrain_regions", "island_lake", lambda lake: lake.update(points=[]), "three points")

    def test_an_unknown_region_shape(self):
        self.assert_rejected("terrain_regions", "island_lake", lambda lake: lake.update(shape="blob"), "rect, circle or polygon")

    def test_a_cliff_road_too_steep_to_walk(self):
        self.assert_rejected("height_shapes", "west_cliff_road", lambda road: road["points"][1].update(height=5), "too steeply")

    def test_raised_ground_without_a_height(self):
        self.assert_rejected("height_shapes", "north_cliffs", lambda cliff: cliff.pop("height"), "positive height")

    def test_an_unknown_kind_of_ground(self):
        self.assert_rejected("height_shapes", "south_rise", lambda hill: hill.update(kind="volcano"), "kind must be")

    def test_a_road_that_goes_nowhere(self):
        self.assert_rejected("roads", "south_road", lambda road: road.update(points=[{"x": 0, "y": 0}]), "two points")

    def test_missing_slope_rules(self):
        records = copy.deepcopy(self.records)
        del records["elevation_rules_default"]["max_walkable_slope_degrees"]
        self.assertTrue(VALIDATOR.validate_map_shapes(records))


if __name__ == "__main__":
    unittest.main()
