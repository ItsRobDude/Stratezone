"""Model textures stay compressed in video memory, with mipmaps for the far zoom.

Godot extracts them from a GLB uncompressed, so a new model needs its .import settings changed once.
"""

import re
import unittest
from pathlib import Path

MODELS = Path(__file__).resolve().parents[2] / "game/assets/models"
VRAM_COMPRESSED = "2"
# A look study that no mission loads.
STUDY_ONLY = {"rifleman_industrial"}


class ModelTextureTests(unittest.TestCase):
    def test_model_textures_are_compressed_with_mipmaps(self) -> None:
        checked = 0
        for sidecar in sorted(MODELS.rglob("*.import")):
            text = sidecar.read_text(encoding="utf-8")
            if 'importer="texture"' not in text or sidecar.parent.name in STUDY_ONLY:
                continue
            checked += 1
            with self.subTest(texture=sidecar.relative_to(MODELS).as_posix()):
                settings = dict(re.findall(r"^([\w/]+)=(.*)$", text, re.MULTILINE))
                self.assertEqual(settings.get("compress/mode"), VRAM_COMPRESSED)
                self.assertEqual(settings.get("mipmaps/generate"), "true")
                # Uniform patterns and small lights smear without it.
                if sidecar.parent.name.endswith("_rts"):
                    self.assertEqual(settings.get("compress/high_quality"), "true")
        self.assertGreaterEqual(checked, 10)


if __name__ == "__main__":
    unittest.main()
