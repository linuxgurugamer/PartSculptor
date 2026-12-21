import unittest
from pathlib import Path

class FuelSwitchLayout(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.ui = (Path(__file__).resolve().parents[2] / 'PartSculptor/FuelSwitchConfigurator/EditorUi.cs').read_text()
    def test_sections(self):
        for label in ('Part/Capacity', 'Setups', 'Active Setup Editor', 'Fill Amt'):
            self.assertIn('"' + label + '"', self.ui)
    def test_fill(self):
        self.assertIn('DisplayCapacity(fuel, capacity * (percent / 100.0))', self.ui)
        self.assertIn('GUILayout.Label(FilledAmount(f)', self.ui)
        self.assertIn('"Hide fill sliders" : "Show fill sliders"', self.ui)
    def test_footer(self):
        self.assertIn('editor.DirtyConfiguration ? "Save for Welded part *"', self.ui)
        self.assertIn('"Fill Available volume", GUILayout.Width(200)', self.ui)
        self.assertIn('DrawSetupActions(oldEnabled, true)', self.ui)
