"""Source-level contracts for the optional informational warning display."""
import re
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text(encoding='utf-8-sig')
H = S.split('static void DrawWeldWarning(', 1)[1].split('static string WarningPanelText(', 1)[0]
D = S.split('if (weldTab == WeldTab.Warnings)', 1)[1].split('if (weldTab == WeldTab.Errors)', 1)[0]
E = S.split('if (weldTab == WeldTab.Errors)', 1)[1].split('if (weldTab == WeldTab.FuelSwitchConfigs)', 1)[0]

class AdvancedWarnings(unittest.TestCase):
    def test_default_off_and_deferred_layout(self):
        reset = S.split('static void ClearWeldCache()', 1)[1].split('Array.Clear(weldTabScroll', 1)[0]
        self.assertIn('showAdvancedWeldWarnings = false;', reset)
        self.assertIn('requestedAdvancedWeldWarnings = null;', reset)
        self.assertIn('Event.current.type == EventType.Layout && requestedAdvancedWeldWarnings.HasValue', S)
        self.assertIn('showAdvancedWeldWarnings = requestedAdvancedWeldWarnings.Value;', S)
        self.assertTrue(D.index('GUILayout.Toggle(showAdvancedWeldWarnings, "Advanced")') < D.index('WeldOriginalMeshWarning'))
    def test_all_yellow_warning_paths_obey_filter(self):
        self.assertIn('if (weldUseOriginalConfig && showAdvancedWeldWarnings)', D)
        calls = re.findall(r'DrawWeldWarning\(.*?\);', D, re.S)
        self.assertEqual(len(calls), 6)
        self.assertTrue(all('showNonToggleable: showAdvancedWeldWarnings' in call for call in calls))
        non_toggle, toggle = H.split('if (deferredToggles != null)', 1)
        self.assertIn('if (showNonToggleable)', non_toggle)
        self.assertIn('return;', non_toggle.split('if (showNonToggleable)', 1)[1])
        self.assertNotIn('if (showNonToggleable)', toggle)
        self.assertIn('if (deferredToggles.Count != 0)', D)
    def test_errors_and_reports_unfiltered(self):
        self.assertIn('bool showNonToggleable = true', H)
        self.assertNotIn('showAdvancedWeldWarnings', E)
        self.assertNotIn('showNonToggleable:', E)
        self.assertNotIn('showAdvancedWeldWarnings', S.split('static string WarningPanelText(', 1)[0].split('static void DrawWeldWarning(', 1)[1])
        self.assertNotIn('showAdvancedWeldWarnings', S.split('if (weldTab == WeldTab.FuelSwitchConfigs)', 1)[1])
        self.assertIn('WriteWeldWarningComments(comment, sources, removeFunctionality);', S)

if __name__ == '__main__': unittest.main()
