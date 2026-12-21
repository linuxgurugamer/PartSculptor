"""Source contracts for stable, non-toggleable-first warning ordering."""
import re
import unittest
from pathlib import Path
from weld_sources import EXPORT_SOURCE
S = EXPORT_SOURCE
H = S.split('static void DrawWeldWarning(', 1)[1].split('static string WarningPanelText(', 1)[0]

class WeldWarningOrder(unittest.TestCase):
    def test_non_toggleable_rows_draw_before_deferral(self):
        eligibility, rest = H.split('if (deferredToggles != null)', 1)
        self.assertIn('affected.Contains(session.ReferencePart)', eligibility)
        self.assertIn('!allowDeselection', eligibility)
        self.assertIn('WarningLink(key, message, style', eligibility)
        self.assertIn('return;', eligibility.split('affected.Contains(session.ReferencePart)', 1)[1])
        deferred, actual = rest.split('bool selected =', 1)
        self.assertIn('deferredToggles.Add(() => DrawWeldWarning(key, message, style, affected, toggledParts, allowDeselection));', deferred)
        self.assertIn('return;', deferred)
        self.assertIn('GUILayout.Toggle(', actual)

    def check_tab(self, tab, next_tab, color, count):
        body = S.split('session.Plan.ClearDiagnostics();', 1)[1].split('if (weldTab == WeldTab.Weld)', 1)[0]
        first, last = body.split('foreach (Action drawToggle in deferredToggles) drawToggle();', 1)
        self.assertIn('var deferredToggles = new List<Action>();', first)
        self.assertIn('RecordDiagnostic("' + color + ':', first)
        self.assertIn('diagnostic.CanDeselectPart, deferredToggles);', first)
        self.assertIn('diagnostic.Severity != severity', first)
        self.assertNotIn('DrawWeldWarning(', last)
        self.assertIn('DrawWarningDeselection("Deselect toggled parts with ' + color + ' warnings"', last)
        return first

    def test_yellow_warning_order(self):
        body = self.check_tab('Warnings', 'Errors', 'yellow', 4)
        self.assertIn('WeldOriginalMeshWarning', body)
        self.assertIn('allowDeselection: RemoveWeldIVAAndCrew || feature.Key != WeldFeatures.Crew', body)

    def test_red_error_order(self):
        body = self.check_tab('Errors', 'FuelSwitchConfigs', 'red', 7)
        self.assertIn('RecordDiagnostic("red:status"', body)

if __name__ == '__main__': unittest.main()
