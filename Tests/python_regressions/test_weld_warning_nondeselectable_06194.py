"""Source-level checks for warnings that cannot be used for bulk deselection."""
import unittest
from pathlib import Path
from weld_sources import EXPORT_SOURCE
S = EXPORT_SOURCE
H = S.split('static void DrawWeldWarning(', 1)[1].split('static string WarningPanelText(', 1)[0]
D = S.split('session.Plan.ClearDiagnostics();', 1)[1].split('RecordDiagnostic(\"red:name\"', 1)[0]
class NonDeselectableWarnings(unittest.TestCase):
    def test_reference_warning_returns_before_toggle_or_deselection(self):
        before, after = H.split('bool selected = !uncheckedWeldWarnings.Contains(key);', 1)
        self.assertIn('affected.Contains(session.ReferencePart)', before)
        self.assertIn('WarningLink(key, message, style);', before)
        self.assertIn('return;', before.split('affected.Contains(session.ReferencePart)', 1)[1])
        self.assertNotIn('GUILayout.Toggle(', before)
        self.assertNotIn('toggledParts.UnionWith(', before)
        self.assertIn('GUILayout.Toggle(', after)
        self.assertIn('toggledParts.UnionWith(', after)
    def test_summed_crew_has_no_deselection_toggle(self):
        self.assertIn('allowDeselection: RemoveWeldIVAAndCrew || feature.Key != WeldFeatures.Crew', D)
        self.assertIn('if (!allowDeselection ||', H)
        self.assertIn('Crew capacity is summed; seat counts may need manual fixes.', S)
    def test_informational_warnings_without_selected_targets(self):
        self.assertIn('affected == null || toggledParts == null', H)
        self.assertIn('!affected.Any(p => p != null && session.SelectedParts.Contains(p))', H)
        self.assertIn('new GUILayout.VerticalScope(GUI.skin.box, GUILayout.ExpandWidth(true))', H)
        self.assertIn('WriteWeldWarningComments(comment, sources, removeFunctionality, plan.Configs);', S)
if __name__ == '__main__': unittest.main()
