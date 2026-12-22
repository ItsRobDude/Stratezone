"""Kneeling and cover numbers that would do nothing, or make a soldier impossible to hit, are rejected."""

from __future__ import annotations

import copy
import importlib.util
from pathlib import Path
import unittest


ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location("validate_content", ROOT / "tools/validate_content.py")
VALIDATOR = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(VALIDATOR)
RULES = "combat_rules_default"
MAP = "map_first_landing_greybox"


class CombatRulesValidationTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        records, errors = VALIDATOR.load_records()
        if errors:
            raise AssertionError(f"content failed to load: {errors}")
        cls.records = records

    def assert_rejected(self, change, words: str):
        records = copy.deepcopy(self.records)
        change(records)
        errors = VALIDATOR.validate_combat_rules(records)
        self.assertEqual(len(errors), 1, errors)
        self.assertIn(words, errors[0])

    def test_shipped_rules_pass(self):
        self.assertEqual(VALIDATOR.validate_combat_rules(self.records), [])

    def test_missing_rules(self):
        self.assert_rejected(lambda records: records.pop(RULES), "missing")

    def test_numbers_out_of_range(self):
        for field, value in (("max_miss_chance", 1.0), ("miss_memory", -0.1), ("kneel_delay_seconds", "2"), ("cover_reach", None), ("kneel_miss_chance", True)):
            with self.subTest(field=field):
                self.assert_rejected(lambda records: records[RULES].update({field: value}), field)

    def test_kneeling_above_the_limit(self):
        self.assert_rejected(lambda records: records[RULES].update(kneel_miss_chance=0.6), "above max_miss_chance")

    def test_unknown_damage_type(self):
        self.assert_rejected(lambda records: records[RULES].update(aimed_damage_types=["balistic"]), "aimed_damage_types")

    def test_who_kneels_is_yes_or_no(self):
        self.assert_rejected(lambda records: records["unit_cadet"].update(can_kneel="yes"), "can_kneel")

    def test_cover_above_the_limit(self):
        for cover in (0.8, -0.1, "0.4"):
            with self.subTest(cover=cover):
                self.assert_rejected(lambda records: records[MAP]["terrain_regions"][0].update(cover=cover), "cover")

    def test_a_second_set_of_rules_is_never_read(self):
        self.assert_rejected(lambda records: records.update(combat_rules_hard=dict(records[RULES])), "never read")


if __name__ == "__main__":
    unittest.main()
