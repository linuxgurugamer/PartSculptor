"""Static contracts; in-game behavior requires KSP."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
SRC = (ROOT / 'PartSculptor/MorphedPartExporter.cs').read_text()
LOADER = (ROOT / 'PartSculptor/WeldedRuntimeLoader.cs').read_text()
class WeldDecouple(unittest.TestCase):
    def test_exclusion(self):
        module = SRC.split('static string WeldModuleExclusion(', 1)[1].split('static string WeldPathExclusion(', 1)[0]
        self.assertIn('name.Equals("ModuleDecouple", StringComparison.OrdinalIgnoreCase)', module)
    def test_config_guards(self):
        for arg in ('source.Config', 'previewText', 'configText'):
            self.assertIn('ValidateWeldDecoupleConfig(' + arg + ');', SRC)
        self.assertIn('ValidateWeldDecoupleConfig(config);', LOADER)
        self.assertIn('string.Equals(n, "ModuleDecouple", StringComparison.OrdinalIgnoreCase)', SRC)
