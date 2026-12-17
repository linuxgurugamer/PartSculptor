"""Source contracts for tab navigation, shared validation and the fixed footer."""
import unittest
from pathlib import Path
SRC = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
DRAW = SRC.split('static void DrawWeld(int id)', 1)[1].split('// Re-scan the physical vessel', 1)[0]

class WeldTabs(unittest.TestCase):
    def test_tabs_and_layout(self):
        self.assertIn('WeldTabLabels = { "Part Selection", "Mod Warnings", "Instructions", "Weld Settings", "Warnings", "Errors", "Weld" }', SRC)
        self.assertIn('Event.current.type == EventType.Layout && requestedWeldTab.HasValue', DRAW)
        self.assertIn('weldTabScroll[(int)weldTab] = GUILayout.BeginScrollView(weldTabScroll[(int)weldTab]', DRAW)
        self.assertIn('weldTab = weldReturnTab = WeldTab.PartSelection;', SRC)
        self.assertIn('Array.Clear(weldTabScroll', SRC)
        self.assertIn('DrawWeldResizeGrip();', DRAW)
    def test_help_returns_to_previous_page(self):
        self.assertIn('showWeldHelpButton && WindowCloseButton.DrawHelp()', DRAW)
        self.assertIn('weldTab == WeldTab.Instructions ? weldReturnTab : WeldTab.Instructions', DRAW)
        self.assertIn('showWeldHelpButton = !ScaleUserSettings.HideWeldingInstructions;', SRC)

    def test_selection_display_and_cleanup(self):
        display = SRC.split('static void RefreshWeldDisplay()', 1)[1].split('static void DrawWeld(int id)', 1)[0]
        for token in ('EffectiveWeldSelection()', 'RestoreWeldHighlights(included)', 'foreach (Part p in weldPhysicalParts)',
                      'WeldOmissionReason(p, weldEligible)', 'WeldInclusionLabel(p)', 'Color.cyan : Color.green',
                      'SetHighlight(true, false)'):
            self.assertIn(token, display)
        self.assertIn('WeldOmissionReason(p, reachable)', SRC)
        self.assertIn('p.SetHighlight(saved.Active, false)', SRC)
        self.assertIn('RestoreWeldHighlights();', SRC.split('static void ClearWeldCache()', 1)[1].split('static void OpenWeld(', 1)[0])
        self.assertIn('RestoreWeldHighlights();', DRAW)
        self.assertIn('Appearance only', SRC)

    def test_warning_tabs_and_buttons(self):
        yellow = DRAW.split('if (weldTab == WeldTab.Warnings)',1)[1].split('if (weldTab == WeldTab.Errors)',1)[0]
        red = DRAW.split('if (weldTab == WeldTab.Errors)',1)[1].split('GUILayout.Label("Parts to weld: "',1)[0]
        self.assertIn('DrawWarningDeselection("Deselect toggled parts with yellow warnings"',yellow)
        self.assertIn('DrawWarningDeselection("Deselect toggled parts with red warnings"',red)
        self.assertNotIn('DrawWeldWarning("red:',yellow)
        self.assertNotIn('DrawWeldWarning("yellow:',red)
        self.assertEqual(DRAW.count('DrawWeldWarning("red:'),red.count('DrawWeldWarning("red:'))
        self.assertEqual(DRAW.count('DrawWeldWarning("yellow:'),yellow.count('DrawWeldWarning("yellow:'))
    def test_options_and_footer(self):
        self.assertIn('bool keep = GUILayout.Toggle(includeWeldSeparators,', SRC)
        self.assertNotIn('GUILayout.Toggle(includeWeldSeparators == false',SRC)
        self.assertIn('bool hatchError = !RemoveWeldIVAAndCrew && weldHatches.Count != 0 && !StaticMuWriter.CanExportWeldHatch(selectedWeldHatch);',DRAW)
        footer = DRAW.split('GUILayout.EndArea();',1)[1]
        self.assertIn('if (weldTab == WeldTab.Weld)',footer)
        self.assertIn('(!hasFunctionality || confirmWeldWarning)',footer)
        self.assertIn('ValidateWeldWarning();',footer)
        self.assertIn('finally { GUI.enabled = enabled; }',footer)
        self.assertIn('float closeWidth = weldTab == WeldTab.Weld ?',footer)
        self.assertIn('"Close"',footer)
        self.assertIn('owner = null; ClearPreview(); ClearWeldCache();',footer)
    def test_fuel_and_warning_acknowledgment(self):
        fuel = SRC.split('if (Fold(Section.Fuel,',1)[1].split('if (Fold(Section.Advanced,',1)[0]
        self.assertIn('OpenWeldFuelConfig();',fuel)
        self.assertIn('Remove saved welded fuel config',fuel)
        self.assertIn('I understand the weld warning',DRAW)
        self.assertIn('if (failed) requestedWeldTab = WeldTab.Errors;',DRAW)
        self.assertIn('if (weldOmissions.Count == 0)',DRAW)
if __name__ == '__main__': unittest.main()
