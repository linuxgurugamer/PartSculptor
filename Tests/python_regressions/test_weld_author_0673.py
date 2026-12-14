"""Source contracts for the generated welded-part author."""
import unittest
from pathlib import Path

SRC = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()

class WeldAuthor0673(unittest.TestCase):
    def test_weld_author_is_not_inherited(self):
        skip = SRC.split('static bool SkipWeldValue(', 1)[1].split('static void CopyWeldValues(', 1)[0]
        self.assertIn('key == "author"', skip)
        cfg = SRC.split('static ConfigNode BuildWeldedConfig(', 1)[1].split('static string WeldedText(', 1)[0]
        self.assertEqual(cfg.count('cfg.AddValue("author", "PartSculptorWelder");'), 1)
        self.assertNotIn('WeldDefault(cfg, "author"', cfg)
        self.assertLess(cfg.index('CopyWeldValues(cfg, sources, removeFunctionality);'), cfg.index('cfg.AddValue("author", "PartSculptorWelder");'))

    def test_weld_only(self):
        self.assertEqual(SRC.count('"PartSculptorWelder"'), 1)
        self.assertIn('cfg.AddValue("author","PartSculptor");', SRC)
