"""Static checks for the PG ring error label (Unity rendering requires KSP)."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
TOOL = (ROOT / 'PartSculptor/ProceduralGeometryTool.cs').read_text()

class RingErrorStyle0531(unittest.TestCase):
    def test_failed_insertion_and_limit_use_error_style(self):
        add = TOOL.split('private void AddRing()', 1)[1].split('private void ApplyRing()', 1)[0]
        commit = TOOL.split('private void Commit(List<ProceduralRing> rings)', 1)[1].split('private void AddRing()', 1)[0]
        self.assertIn('status = "Maximum of six cross-sections"', add)
        self.assertIn('Commit(rings)', add)
        self.assertIn('status = "Cannot modify geometry: " + error', commit)
        self.assertIn('status == "Maximum of six cross-sections"', TOOL)
        self.assertIn('status.StartsWith("Cannot modify geometry:", StringComparison.Ordinal)', TOOL)

    def test_error_label_is_bold_red_and_wrapped_without_mutating_skin(self):
        style = TOOL.split('if (ringError)', 1)[1]
        self.assertIn('new GUIStyle(GUI.skin.label)', style)
        self.assertIn('fontStyle = FontStyle.Bold, wordWrap = true', style)
        self.assertIn('errorStyle.normal.textColor = Color.red', style)
        self.assertIn('GUILayout.Label(status, errorStyle)', style)
        self.assertIn('else GUILayout.Label(status)', style)

if __name__ == '__main__':
    unittest.main()
