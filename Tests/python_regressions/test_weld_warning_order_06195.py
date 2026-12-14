"""Source contracts for stable, non-toggleable-first warning ordering."""
import re
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text(encoding='utf-8-sig')
H = S.split('static void DrawWeldWarning(', 1)[1].split('static string WarningPanelText(', 1)[0]

class WeldWarningOrder(unittest.TestCase):
    def test_non_toggleable_rows_draw_before_deferral(self):
        eligibility, rest = H.split('if (deferredToggles != null)', 1)
        self.assertIn('affected.Contains(weldAnchor)', eligibility)
        self.assertIn('!allowDeselection', eligibility)
        self.assertIn('GUILayout.Label(message, style', eligibility)
        self.assertIn('return;', eligibility.split('affected.Contains(weldAnchor)', 1)[1])
        deferred, actual = rest.split('bool selected =', 1)
        self.assertIn('deferredToggles.Add(() => DrawWeldWarning(key, message, style, affected, toggledParts, allowDeselection));', deferred)
        self.assertIn('return;', deferred)
        self.assertIn('GUILayout.Toggle(', actual)

    def check_tab(self, tab, next_tab, color, count):
        body = S.split('if (weldTab == WeldTab.' + tab + ')', 1)[1].split('if (weldTab == WeldTab.' + next_tab + ')', 1)[0]
        first, last = body.split('foreach (Action drawToggle in deferredToggles) drawToggle();', 1)
        self.assertIn('var deferredToggles = new List<Action>();', first)
        calls = re.findall(r'DrawWeldWarning\(.*?\);', first, re.S)
        affected_calls = [call for call in calls if color + 'Parts' in call]
        self.assertEqual(len(affected_calls), count)
        self.assertTrue(all('deferredToggles: deferredToggles' in call for call in affected_calls))
        self.assertNotIn('DrawWeldWarning(', last)
        self.assertIn('DrawWarningDeselection("Deselect toggled parts with ' + color + ' warnings"', last)
        return first

    def test_yellow_warning_order(self):
        body = self.check_tab('Warnings', 'Errors', 'yellow', 4)
        self.assertIn('WeldOriginalMeshWarning', body)
        self.assertIn('allowDeselection: removeWeldFunctionality || feature.Key != MorphedPartExporter.WeldFeatures.Crew', body)

    def test_red_error_order(self):
        body = self.check_tab('Errors', 'FuelSwitchConfigs', 'red', 6)
        self.assertIn('DrawWeldWarning("red:status"', body)

if __name__ == '__main__': unittest.main()
