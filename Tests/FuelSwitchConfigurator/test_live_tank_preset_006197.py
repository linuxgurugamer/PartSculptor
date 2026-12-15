"""Source-level checks and arithmetic examples; KSP execution not covered."""
import unittest
from source_layout import SOURCES

P = SOURCES['PresetManager']
U = SOURCES['EditorUi']

class LiveTankPreset(unittest.TestCase):
    def test_live_resource_capture_independent_of_edit_setup(self):
        method = P.split('public void SaveCurrentTankPreset()', 1)[1].split('public void SaveRatioPreset()', 1)[0]
        for text in ('editor.part.Resources', 'resource.maxAmount', 'resource.amount', 'if (capacity == 0) continue;', '100 * Math.Max(0, Math.Min(capacity, amount)) / capacity', 'MakePresetSetup(setup)', 'AddPresets(', 'setup.Fuels.Count == 0'):
            self.assertIn(text, method)
        self.assertNotIn('editor.setups', method)
        self.assertIn('!editor.weldedMode && !editor.externalImport && editor.loadedGeneratedPath == null && IsCraftPart(editor.part)', P)

    def test_ui_and_existing_save_paths(self):
        self.assertIn('GUILayout.Button("Copy tank / setup to preset...")', U)
        self.assertIn('GUILayout.Button("Save current tank as preset")', U)
        self.assertIn('library.QueuePreset(library.SaveCurrentTankPreset)', U)
        self.assertIn('library.presetsLoaded && library.CanCopyCurrentTank', U)
        for text in ('Save current setup as preset', 'Save all setups as group'):
            self.assertIn(text, U)
        self.assertIn('CommitPresets(entries); selectedPreset = last;', P)

    def test_capacity_ratio_and_fill_examples(self):
        capacities = [180, 220]
        amounts = [90, 0]
        weights = [c / sum(capacities) for c in capacities]
        fills = [100 * max(0, min(c, a)) / c for c, a in zip(capacities, amounts)]
        self.assertEqual(weights, [.45, .55])
        self.assertEqual(fills, [50, 0])
        self.assertEqual([4000*w/5 for w in weights], [360, 440])

if __name__ == '__main__': unittest.main()
