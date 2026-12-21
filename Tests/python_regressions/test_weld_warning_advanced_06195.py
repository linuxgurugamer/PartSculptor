"""Source-level contracts for the optional informational warning display."""
import re
import unittest
from pathlib import Path
from weld_sources import EXPORT_SOURCE
S = EXPORT_SOURCE
H = S.split('static void DrawWeldWarning(', 1)[1].split('static string WarningPanelText(', 1)[0]
D = S.split('session.Plan.ClearDiagnostics();', 1)[1].split('RecordDiagnostic(\"red:name\"', 1)[0]
E = S.split('RecordDiagnostic("red:name"', 1)[1].split('GUILayout.Label("Parts to weld: "', 1)[0]

class AdvancedWarnings(unittest.TestCase):
    def test_default_off_and_deferred_layout(self):
        reset = S.split('static void ClearWeldCache()', 1)[1].split('Array.Clear(weldTabScroll', 1)[0]
        self.assertIn('showAdvancedWeldWarnings = false;', reset)
        self.assertIn('requestedAdvancedWeldWarnings = null;', reset)
        self.assertIn('Event.current.type == EventType.Layout && requestedAdvancedWeldWarnings.HasValue', S)
        self.assertIn('showAdvancedWeldWarnings = requestedAdvancedWeldWarnings.Value;', S)
        self.assertTrue(E.index('GUILayout.Toggle(showAdvancedWeldWarnings, "Advanced")') < E.index('foreach (var diagnostic in session.Plan.Diagnostics)'))
    def test_all_yellow_warning_paths_obey_filter(self):
        self.assertIn('if (session.UseOriginalConfig && WeldSettings.WarnOriginalConfig)', D)
        self.assertIn('diagnostic.Advanced && !showAdvancedWeldWarnings', E)
        self.assertIn('item.Advanced = item.Severity == WeldSeverity.Warning && !item.CanDeselectPart;', S)
        non_toggle, toggle = H.split('if (deferredToggles != null)', 1)
        self.assertIn('if (showNonToggleable)', non_toggle)
        self.assertIn('return;', non_toggle.split('if (showNonToggleable)', 1)[1])
        self.assertNotIn('if (showNonToggleable)', toggle)
        self.assertIn('if (deferredToggles.Count != 0)', E)
    def test_errors_and_reports_unfiltered(self):
        self.assertIn('bool showNonToggleable = true', H)
        self.assertIn('yellow ? WeldSeverity.Warning : WeldSeverity.Error', E)
        self.assertNotIn('showNonToggleable:', E)
        self.assertNotIn('showAdvancedWeldWarnings', S.split('static string WarningPanelText(', 1)[0].split('static void DrawWeldWarning(', 1)[1])
        self.assertNotIn('showAdvancedWeldWarnings', S.split('GUILayout.Label("Parts to weld: "', 1)[1])
        self.assertIn('WriteWeldWarningComments(comment, sources, removeFunctionality, plan.Configs);', S)

if __name__ == '__main__': unittest.main()
