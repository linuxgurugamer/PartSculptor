"""Source contracts for independently toggled warning rows; Unity GUI needs runtime testing."""
import unittest
from pathlib import Path
from weld_sources import method, EXPORT_SOURCE
S = EXPORT_SOURCE
H = method(S, 'static void DrawWeldWarning(')
D = S.split('static void DrawWeld(int id)',1)[1].split('// Re-scan the physical vessel',1)[0]
class WeldWarningToggleTests(unittest.TestCase):
    def test_empty_toggle_and_wrapped_box(self):
        self.assertIn('bool selected = !uncheckedWeldWarnings.Contains(key);', H)
        self.assertIn('GUILayout.Toggle(selected, GUIContent.none, HatchCheckboxStyle()', H)
        self.assertIn('new GUILayout.VerticalScope(GUI.skin.box, GUILayout.ExpandWidth(true))', H)
        self.assertIn('WarningLink(key, message, style);', H)
        self.assertIn('uncheckedWeldWarnings.Clear();', S)
        self.assertNotIn('WeldBullet(', S)
    def test_warning_targets_and_separate_groups(self):
        self.assertIn('if (selected && affected != null && toggledParts != null)', H)
        self.assertIn('toggledParts.UnionWith(affected.Where(p => p != null && session.SelectedParts.Contains(p)))', H)
        self.assertIn('groupParts.Add(part);', S)
        self.assertIn('(partFeatures & feature) == 0', S)
        self.assertIn('group.Add(p);', S)
        self.assertIn('WarningPanelText(reason), group.Value);', D)
        self.assertIn('feature.Value,', D)
        self.assertIn('DrawWarningDeselection("Deselect toggled parts with red warnings", redParts, wrap);', D)
        self.assertIn('DrawWarningDeselection("Deselect toggled parts with yellow warnings", yellowParts, wrap);', D)
    def test_toggle_does_not_change_export_validity(self):
        self.assertNotIn('confirmWeldWarning', H)
        self.assertIn('(!hasFunctionality || confirmWeldWarning)', D)
        self.assertIn('p != session.ReferencePart && session.SelectedParts.Contains(p)', S)
        self.assertIn('session.SelectedParts.ExceptWith(requestedWarningDeselection.Where(p => p != session.ReferencePart));', S)
        self.assertIn('WriteWeldWarningComments(comment, sources, removeFunctionality, plan.Configs);', S)
if __name__ == '__main__': unittest.main()
