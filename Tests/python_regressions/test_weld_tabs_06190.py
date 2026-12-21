"""Source contracts for tab navigation, shared validation and the fixed footer."""
import unittest
from pathlib import Path
from weld_sources import EXPORT_SOURCE
SRC = EXPORT_SOURCE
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
        for token in ('draft.IncludedParts', 'RestoreWeldHighlights(included)', 'foreach (Part p in weldPhysicalParts)',
                      'WeldOmissionReason(p, weldEligible)', 'entry.Reason', 'Color.cyan : Color.green',
                      'SetHighlight(true, false)'):
            self.assertIn(token, display)
        self.assertIn('string reason = resolved.Excluded[p]', SRC)
        self.assertIn('p.SetHighlight(saved.Active, false)', SRC)
        self.assertIn('RestoreWeldHighlights();', SRC.split('static void ClearWeldCache()', 1)[1].split('static void OpenWeld(', 1)[0])
        self.assertIn('RestoreWeldHighlights();', DRAW)
        self.assertIn('Appearance only', SRC)

    def test_warning_tabs_and_buttons(self):
        yellow = DRAW.split('session.Plan.ClearDiagnostics();', 1)[1].split('RecordDiagnostic(\"red:name\"', 1)[0]
        red = DRAW.split('RecordDiagnostic("red:name"',1)[1].split('GUILayout.Label("Parts to weld: "',1)[0]
        self.assertIn('DrawWarningDeselection("Deselect toggled parts with yellow warnings"',DRAW)
        self.assertIn('DrawWarningDeselection("Deselect toggled parts with red warnings"',DRAW)
        self.assertNotIn('RecordDiagnostic("red:',yellow)
        self.assertNotIn('RecordDiagnostic("yellow:',red)
        self.assertEqual(DRAW.count('RecordDiagnostic("red:'),1 + red.count('RecordDiagnostic("red:'))
        self.assertEqual(DRAW.count('RecordDiagnostic("yellow:'),yellow.count('RecordDiagnostic("yellow:'))
    def test_options_and_footer(self):
        self.assertIn('bool keep = GUILayout.Toggle(session.IncludeSeparators == true,', SRC)
        self.assertIn('GUILayout.Toggle(session.IncludeSeparators == false',SRC)
        self.assertIn('hatchError = !RemoveWeldIVAAndCrew && draft.Hatches.Count != 0 && !StaticMuWriter.CanExportWeldHatch(session.SelectedHatch);',DRAW)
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
