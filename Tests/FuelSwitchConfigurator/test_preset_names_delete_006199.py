"""Source-level checks for manual naming, confirmed deletion and stock defaults."""
import unittest
from source_layout import SOURCES

P = SOURCES['PresetManager']
U = SOURCES['EditorUi']
E = SOURCES['FuelSwitchConfigurator']


class PresetNamesAndDeletion(unittest.TestCase):
    def test_manual_save_name_validation(self):
        m = P.split('public string SaveNameProblem', 1)[1].split('public void SelectPreset(', 1)[0]
        for token in ('!presetsLoaded', '(presetName ?? "").Trim()', 'name.Length == 0', 'name.Length > 200',
                      'presets.Any(p => string.Equals(p.name.Trim(), name, StringComparison.OrdinalIgnoreCase))',
                      'if (problem != null) throw new Exception(problem);'):
            self.assertIn(token, m)
        self.assertNotIn('p.category', m)
        self.assertNotIn('p.group', m)
        strict = P.split('if (requireUniqueName)', 1)[1].split('else', 1)[0]
        self.assertIn('entries.Any(x => string.Equals(x.name.Trim(), p.name, StringComparison.OrdinalIgnoreCase))', strict)
        self.assertIn('throw new Exception', strict)
        self.assertNotIn('stem', strict)
        for start, end in [('SaveSetupPreset', 'CanCopyCurrentTank'), ('SaveCurrentTankPreset', 'SaveRatioPreset'), ('SaveRatioPreset', 'ApplySelectedPreset')]:
            method = P.split('public void ' + start, 1)[1].split(end, 1)[0]
            self.assertIn('name = RequireSaveName()', method)
            self.assertIn('requireUniqueName: true', method)

    def test_ui_gates_every_manual_save(self):
        pane = U.split('void DrawPresetsPane()', 1)[1].split('void DrawSwitchersPane(', 1)[0]
        self.assertIn('string nameProblem = library.SaveNameProblem;', pane)
        self.assertIn('if (nameProblem != null) DrawWarning(nameProblem);', pane)
        self.assertIn('bool canSaveName = nameProblem == null;', pane)
        for label in ('Save current setup as preset', 'Save all setups as group', 'Save current tank as preset', 'Save engine ratio as preset'):
            before = pane.split('GUILayout.Button("' + label + '")', 1)[0]
            self.assertIn('canSaveName', before.rsplit('GUI.enabled =', 1)[1])
        self.assertNotIn('"Save setup as preset"', pane)

    def test_delete_requires_confirmation_and_commits_before_mutation(self):
        self.assertIn('"Delete group" : "Delete preset"', U)
        self.assertIn('library.RequestDeletePreset(deleteTarget)', U)
        self.assertIn('GUILayout.Button("Confirm delete")', U)
        self.assertIn('library.DeletePreset(deleteTarget)', U)
        self.assertIn('library.pendingDeletePreset = null', U)
        method = P.split('public void DeletePreset(', 1)[1].split('public void AddPresets(', 1)[0]
        for token in ('preset != pendingDeletePreset', 'preset != selectedPreset', '!presets.Contains(preset)', 'entries.Remove(preset)', 'CommitPresets(entries)', 'selectedPreset = null; pendingDeletePreset = null;'):
            self.assertIn(token, method)
        self.assertLess(method.index('CommitPresets(entries)'), method.index('selectedPreset = null'))
        self.assertNotIn('editor.setups', method)
        self.assertIn('library.SelectPreset(p)', U)

    def test_deleted_stock_defaults_do_not_reappear(self):
        reload = P.split('public void ReloadPresets()', 1)[1].split('void CommitPresets(', 1)[0]
        self.assertIn('text == null ? new FuelPreset[0] : DecodeLibrary(text)', reload)
        self.assertIn('presets.Clear(); presets.AddRange(entries);', reload)
        self.assertNotIn('StockPresets()', P)
        self.assertNotIn('stockDefaultsInitialized', P)
        self.assertIn('string text = EncodeLibrary(entries);', P)


if __name__ == '__main__':
    unittest.main()
