"""Every unit needs a tag that some weapon targets. Without one it takes no damage at all."""

from __future__ import annotations

import copy
import importlib.util
from pathlib import Path
import unittest


ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location("validate_content", ROOT / "tools/validate_content.py")
VALIDATOR = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(VALIDATOR)


class UnitTargetValidationTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        records, errors = VALIDATOR.load_records()
        if errors:
            raise AssertionError(f"content failed to load: {errors}")
        cls.records = records

    def target_errors(self, records) -> list[str]:
        return [error for error in VALIDATOR.validate_unit_and_building_combat_fields(records) if "any weapon" in error]

    def test_shipped_units_can_be_hurt(self):
        self.assertEqual(self.target_errors(self.records), [])

    def test_unit_without_a_targetable_tag_is_rejected(self):
        records = copy.deepcopy(self.records)
        records["unit_commander"]["tags"] = ["commander", "fragile", "mission_critical"]
        errors = self.target_errors(records)
        self.assertEqual(len(errors), 1)
        self.assertIn("unit_commander", errors[0])

    def test_an_objective_that_names_the_unit_is_no_weapon(self):
        records = copy.deepcopy(self.records)
        records["unit_commander"]["tags"] = ["unit_commander", "mission_critical"]
        errors = self.target_errors(records)
        self.assertEqual(len(errors), 1)
        self.assertIn("unit_commander", errors[0])

    def test_a_weapon_without_filters_hits_everybody(self):
        records = copy.deepcopy(self.records)
        records["unit_commander"]["tags"] = ["commander"]
        records["unit_tank"]["target_filters"] = []
        self.assertEqual(self.target_errors(records), [])


if __name__ == "__main__":
    unittest.main()
