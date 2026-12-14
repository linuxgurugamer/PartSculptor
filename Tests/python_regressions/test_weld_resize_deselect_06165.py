"""Source-level checks for weld window resize and warning selection (Unity runtime not exercised)."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
D = S.split('static void DrawWeld(int id)',1)[1].split('// Re-scan the physical vessel',1)[0]
class WeldResizeDeselect(unittest.TestCase):
    def test_resize_is_weld_only_and_footer_reserved(self):
        self.assertIn('DrawWeldResizeGrip();', D)
        self.assertIn('window.width - 4f * Padding - WeldResizeGrip', D)
        self.assertIn('bool weldSize = welding && !weldCompleted;', S)
        self.assertIn('weldSize ? weldWindowSize.x : PreferredWidth', S)
        self.assertIn('GUIUtility.hotControl = control;', S)
        self.assertIn('weldResizeRequested = weldResizeStart + e.mousePosition - weldResizeMouse;', S)
        self.assertIn('window, DrawWeld, "PartSculptor - Weld parts");\n                        ApplyWeldResize();', S)
        self.assertIn('Screen.width - ScreenMargin - window.x', S)
    def test_warning_targets_are_part_instances(self):
        self.assertIn('if (warningParts != null) warningParts.Add(part);', S)
        self.assertIn('if (partFeatures != WeldFeatures.None && warningParts != null) warningParts.Add(p);', S)
        self.assertIn('DrawWarningDeselection("Deselect toggled parts with red warnings", redParts, wrap);', D)
        self.assertIn('DrawWarningDeselection("Deselect toggled parts with yellow warnings", yellowParts, wrap);', D)
        self.assertIn('p != weldAnchor && weldSelection.Contains(p)', S)
    def test_selection_deferred_and_revalidated(self):
        a = S.split('static void ApplyWarningDeselection()',1)[1].split('static void RefreshWeldHatches()',1)[0]
        self.assertIn('weldSelection.ExceptWith(requestedWarningDeselection.Where(p => p != weldAnchor));', a)
        self.assertIn('UpdateWeldSelection(previous);', a)
        self.assertIn('ClearPreview();', a)
        self.assertIn('confirmWeldWarning = false;', a)
        self.assertIn('weldSelection.IntersectWith(MorphedPartExporter.ConnectedWeldParts(weldAnchor, weldSelection, true));', S)
        self.assertIn('RefreshWeldCache();\n                            ApplyWarningDeselection();', S)
if __name__ == '__main__': unittest.main()
