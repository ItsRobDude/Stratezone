"""Hub exits must load as real coordinates outside every part of their footprint."""

from __future__ import annotations

import copy
import importlib.util
from pathlib import Path
import unittest


ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location("validate_content", ROOT / "tools/validate_content.py")
VALIDATOR = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(VALIDATOR)


class ExitPointValidationTests(unittest.TestCase):
    rect = {"shape": "rect", "center": {"x": 0, "y": 0}, "size": {"x": 6, "y": 6}}

    @classmethod
    def setUpClass(cls):
        cls.records, errors = VALIDATOR.load_records()
        if errors:
            raise AssertionError(errors)

    def exit_errors(self, **changes):
        records = copy.deepcopy(self.records)
        records["building_colony_hub"].update(changes)
        return VALIDATOR.validate_building_exit_points(records)

    def test_shipped_exit_passes(self):
        self.assertEqual(VALIDATOR.validate_building_exit_points(self.records), [])

    def test_spawner_requires_exit(self):
        records = copy.deepcopy(self.records)
        del records["building_colony_hub"]["exit_point"]
        self.assertTrue(VALIDATOR.validate_building_exit_points(records))
        self.assertTrue(self.exit_errors(exit_point=None))

    def test_spawn_flag_is_boolean(self):
        for value in (None, 1, "true"):
            with self.subTest(value=value):
                self.assertTrue(self.exit_errors(provides_spawn_location=value))

    def test_malformed_or_non_finite_coordinates_are_rejected(self):
        for value in ([0, 4.75], {"y": 4.75}, {"x": True, "y": 4.75}, {"x": "0", "y": 4.75},
                      {"x": float("nan"), "y": 4.75}, {"x": 0, "y": float("inf")}, {"x": 1e39, "y": 0}):
            with self.subTest(value=value):
                self.assertTrue(self.exit_errors(exit_point=value))

    def test_exit_cannot_touch_or_enter_rect(self):
        for point in ({"x": 0, "y": 0}, {"x": 0, "y": 3}, {"x": 3, "y": 3}):
            with self.subTest(point=point):
                self.assertTrue(self.exit_errors(footprint=[self.rect], exit_point=point))

    def test_every_circle_and_polygon_part_is_checked(self):
        # Keep this point exactly on the circle and inside the triangle even as the live ramp changes.
        point = {"x": 0, "y": 4.75}
        self.assertEqual(self.exit_errors(footprint=[self.rect], exit_point=point), [])
        for part in (
            {"shape": "circle", "center": {"x": 0, "y": 4}, "radius": 0.75},
            {"shape": "polygon", "points": [{"x": -1, "y": 4}, {"x": 1, "y": 4}, {"x": 0, "y": 5}]},
        ):
            with self.subTest(part=part):
                footprint = [self.rect, part]
                self.assertTrue(self.exit_errors(footprint=footprint, exit_point=point))
                if part["shape"] == "polygon":
                    part["points"].reverse()
                    self.assertTrue(self.exit_errors(footprint=footprint, exit_point=point))

    def test_non_spawner_cannot_define_exit(self):
        self.assertTrue(self.exit_errors(provides_spawn_location=False))


if __name__ == "__main__":
    unittest.main()
