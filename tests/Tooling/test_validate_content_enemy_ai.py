"""Enemy behavior is tuned in data, so a typo there has to fail loudly instead of doing nothing."""

from __future__ import annotations

import copy
import importlib.util
from pathlib import Path
import unittest


ROOT = Path(__file__).resolve().parents[2]
SPEC = importlib.util.spec_from_file_location("validate_content", ROOT / "tools/validate_content.py")
VALIDATOR = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(VALIDATOR)


class EnemyAiValidationTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        records, errors = VALIDATOR.load_records()
        if errors:
            raise AssertionError(f"content failed to load: {errors}")
        cls.records = records

    def setUp(self):
        self.edited = copy.deepcopy(self.records)
        self.profile = self.edited["mission_first_landing"]["enemy_ai_profile"]

    def assert_one_error(self, text: str):
        errors = VALIDATOR.validate_enemy_ai(self.edited)
        self.assertEqual(len(errors), 1, errors)
        self.assertIn(text, errors[0])

    def test_shipped_data_passes(self):
        self.assertEqual(VALIDATOR.validate_enemy_ai(self.records), [])

    def test_misspelled_override_is_rejected(self):
        self.profile["doctrine_overrides"]["help_sise"] = 3
        self.assert_one_error("help_sise")

    def test_adaptation_overrides_check_counts_distances_times_and_flags(self):
        for field, invalid in {
            "adapt_after_lost_groups": 1.5,
            "adapt_guardians": -1,
            "adapt_memory_seconds": True,
            "adapt_loss_radius": -2,
            "adapt_cut_power": 1,
        }.items():
            with self.subTest(field=field):
                self.setUp()
                self.profile["doctrine_overrides"][field] = invalid
                self.assert_one_error(field)

    def test_retired_profile_field_is_rejected(self):
        self.profile["attack_group_size"] = 1
        self.assert_one_error("attack_group_size")

    def test_missing_doctrine_field_is_rejected(self):
        del self.edited["ai_doctrine_standard"]["help_size"]
        self.assert_one_error("help_size")

    def test_empty_attack_sizes_are_rejected(self):
        self.profile["attack_group_sizes"] = []
        self.assert_one_error("attack_group_sizes")

    def test_expansion_requires_a_boolean(self):
        self.profile["expand_after_home_well_depletion"] = "false"
        self.assert_one_error("expand_after_home_well_depletion must be true or false")

    def test_focus_takes_markers_units_and_buildings_only(self):
        self.profile["doctrine_overrides"]["attack_focus"] = ["central_choke", "unit_rover", "building_colony_hub", "any_known_unit"]
        self.assertEqual(VALIDATOR.validate_enemy_ai(self.edited), [])
        self.profile["doctrine_overrides"]["attack_focus"] = ["marker_that_is_not_there"]
        self.assert_one_error("marker_that_is_not_there")

    def test_focus_names_each_target_once(self):
        self.profile["doctrine_overrides"]["attack_focus"] = ["central_choke", "central_choke"]
        self.assert_one_error("twice")

    def test_home_markers_have_to_exist(self):
        for field in ("hub_marker", "extractor_marker", "rally_marker"):
            with self.subTest(field=field):
                self.setUp()
                self.profile[field] = "enemy_bsae"
                self.assert_one_error("enemy_bsae")

    def test_a_marker_left_to_its_default_has_to_exist_too(self):
        del self.profile["rally_marker"]
        self.assertEqual(VALIDATOR.validate_enemy_ai(self.edited), [])
        mission = self.edited["mission_first_landing"]
        mission["mission_markers"] = [marker for marker in mission["mission_markers"] if marker["id"] != "enemy_rally"]
        self.assert_one_error("enemy_rally")

    def test_a_profile_needs_a_name(self):
        for value in (None, "", 7):
            with self.subTest(value=value):
                self.setUp()
                self.profile["id"] = value
                self.assert_one_error("id must be a name")
        self.setUp()
        del self.profile["id"]
        self.assert_one_error("id must be a name")

    def test_null_is_not_the_same_as_left_out(self):
        for field in ("attack_group_sizes", "rebuild_sites", "wall_guard_markers", "doctrine_overrides"):
            with self.subTest(field=field):
                self.setUp()
                self.profile[field] = None
                self.assert_one_error(f"{field} must not be null")

    def test_a_mission_with_enemies_needs_a_profile(self):
        for leave_out in (True, False):
            with self.subTest(leave_out=leave_out):
                self.setUp()
                ridge = self.edited["mission_wells_at_the_ridge"]
                if leave_out:
                    del ridge["enemy_ai_profile"]
                else:
                    ridge["enemy_ai_profile"] = None
                self.assert_one_error("needs an enemy_ai_profile")

                # Nobody to command, nothing to say about it.
                ridge["starting_entities"] = [entity for entity in ridge["starting_entities"] if entity["faction_id"] != "faction_private_military"]
                self.assertEqual(VALIDATOR.validate_enemy_ai(self.edited), [])

    def test_the_game_can_read_every_whole_number(self):
        self.assertEqual(VALIDATOR.validate_whole_numbers(self.records), [])
        places = {
            "random_seed": lambda: self.profile,
            "patrol_group_size": lambda: self.edited["mission_wells_at_the_ridge"]["enemy_ai_profile"],
            "max_central_well_rebuilds": lambda: self.edited["mission_wells_at_the_ridge"]["enemy_ai_profile"],
            "enemy_attack_group_size": lambda: self.edited["mission_wells_at_the_ridge"]["mission_triggers"][0],
            "amount": lambda: self.edited["mission_first_landing"]["starting_resources"][0],
            "health": lambda: self.edited["unit_rifleman"],
        }
        for field, place in places.items():
            for value in (1.5, 2.0, True, None, -1, 2**31, "3"):
                with self.subTest(field=field, value=value):
                    self.setUp()
                    place()[field] = value
                    errors = VALIDATOR.validate_whole_numbers(self.edited)
                    self.assertEqual(len(errors), 1, errors)
                    self.assertIn(f"{field} must be a whole number", errors[0])

    def test_true_is_not_a_delay(self):
        self.profile["first_attack_delay_seconds"] = True
        errors = VALIDATOR.validate_mission_profiles(self.edited)
        self.assertEqual(len(errors), 1, errors)
        self.assertIn("first_attack_delay_seconds", errors[0])

    def test_rebuild_sites_have_to_be_a_list(self):
        self.profile["rebuild_sites"] = {"building_id": "building_pylon", "marker": "enemy_power"}
        self.assert_one_error("rebuild_sites must be a list")

    def test_rebuild_site_needs_a_real_marker(self):
        self.profile["rebuild_sites"] = [{"building_id": "building_pylon", "marker": "nowhere"}]
        self.assert_one_error("nowhere")


if __name__ == "__main__":
    unittest.main()
