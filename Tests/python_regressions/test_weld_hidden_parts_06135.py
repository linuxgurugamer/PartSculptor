"""Static regression contracts for hidden weld candidates."""
import unittest
from pathlib import Path
SRC = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
class HiddenWeldParts(unittest.TestCase):
    def test_hidden_on_open_and_refresh(self):
        self.assertIn('!MorphedPartExporter.HideWeldCandidate(candidate)', SRC)
        self.assertIn('weldCandidates.RemoveAll(p => p != null && MorphedPartExporter.HideWeldCandidate(p))', SRC)
    def test_shared_exclusions(self):
        self.assertIn('reason == "Solar panel" || reason == "Conformal Decal"', SRC)
        self.assertIn('name.Equals("ModuleDeployableSolarPanel", StringComparison.OrdinalIgnoreCase)', SRC)
        self.assertIn('name.StartsWith("ModuleConformal", StringComparison.OrdinalIgnoreCase)', SRC)
        self.assertIn('normalized.IndexOf("/ConformalDecals/",', SRC)
        self.assertIn('string exclusion = WeldExclusionReason(p);', SRC)
