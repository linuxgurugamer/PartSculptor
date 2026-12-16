"""Source-level integration checks for the saved Instructions visibility preference."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
S = (ROOT / 'PartSculptor/MorphedPartExporter.cs').read_text()
SETTINGS = (ROOT / 'PartSculptor/ScaleSettingsWindow.cs').read_text()
TABS = S.split('static WeldTab[] VisibleWeldTabs(', 1)[1].split('static bool weldReStockInstalled', 1)[0]
OPEN = S.split('internal static void OpenWeld(', 1)[1].split('static HashSet<Part> EffectiveWeldSelection(', 1)[0]
DRAW = S.split('static void DrawWeld(int id)', 1)[1].split('// Re-scan the physical vessel', 1)[0]
INSTRUCTIONS = S.split('static void DrawWeldInstructions(', 1)[1].split('static void DrawWeldModWarnings(', 1)[0]
SAVE_ONLY = SETTINGS.split('internal static bool SaveHideWeldingInstructionsOnly(', 1)[1].split('// Save only this preference', 1)[0]

class HideInstructions(unittest.TestCase):
    def test_independent_optional_tabs_and_initial_order(self):
        self.assertIn('WeldTabLabels = { "Instructions", "Mod Warnings", "Part Selection",', S)
        self.assertIn('tab != WeldTab.Instructions || !hideInstructions', TABS)
        self.assertIn('tab != WeldTab.ModWarnings || hasModWarnings', TABS)
        self.assertIn('Enumerable.Range(0, WeldTabLabels.Length)', TABS)
        self.assertIn('VisibleWeldTabs(ScaleUserSettings.HideWeldingInstructions, HasWeldModWarnings)', OPEN)
        self.assertIn('weldTab = weldVisibleTabs[0];', OPEN)
        self.assertIn('tabIndex = Array.IndexOf(weldVisibleTabs, weldTab)', DRAW)
        self.assertIn('requestedWeldTab = weldVisibleTabs[tab]', DRAW)

    def test_deferred_visibility_and_toggle_top(self):
        self.assertIn('bool chosen = GUILayout.Toggle(hidden, "Hide welding Instructions tab")', INSTRUCTIONS)
        self.assertLess(INSTRUCTIONS.index('GUILayout.Toggle(hidden'), INSTRUCTIONS.index('LoadWeldInstructions();'))
        self.assertIn('SetHideWeldingInstructionsFromWelder(chosen, out weldInstructionsPreferenceError)', INSTRUCTIONS)
        self.assertIn('Takes effect after closing the welding window.', INSTRUCTIONS)
        self.assertNotIn('VisibleWeldTabs(', DRAW)
        self.assertNotIn('VisibleWeldTabs(', INSTRUCTIONS)
        self.assertNotIn('weldVisibleTabs =', DRAW)
        self.assertIn('weldVisibleTabs = null;', S)

    def test_single_preference_write_and_load(self):
        self.assertIn('n.GetValue("hideWeldingInstructions")', SETTINGS)
        self.assertIn('hideWeldingInstructions = parsed;', SETTINGS)
        self.assertIn('ConfigNode.Load(path)', SAVE_ONLY)
        self.assertIn('node.SetValue("hideWeldingInstructions", hidden.ToString(), true)', SAVE_ONLY)
        self.assertIn('File.Replace(temporary, path, null)', SAVE_ONLY)
        self.assertLess(SAVE_ONLY.index('File.Replace('), SAVE_ONLY.index('hideWeldingInstructions = hidden;'))
        self.assertNotIn('SaveDefaults(', SAVE_ONLY)

    def test_settings_page_save_apply_cancel(self):
        for token in ('HideWeldingInstructions = hideWeldingInstructions,',
                      'hideWeldingInstructions = snapshot.HideWeldingInstructions;',
                      'opened.HideWeldingInstructions = hideWeldingInstructions;',
                      'hideWeldingInstructions = opened.HideWeldingInstructions;',
                      'hideWeldingInstructions = ScaleUserSettings.HideWeldingInstructions;',
                      'GUILayout.Toggle(hideWeldingInstructions,',
                      'node.AddValue("hideWeldingInstructions", hideWeldingInstructionsValue);',
                      'hideWeldingInstructions = hideWeldingInstructionsValue;',
                      'hideWeldingInstructions, out error))',
                      'activeWindow.hideWeldingInstructions = hidden;'):
            self.assertIn(token, SETTINGS)

if __name__ == '__main__':
    unittest.main()
