"""Source contracts for display-only module filtering and runtime warning attribution."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text(encoding='utf-8-sig')
UI = S.split('static void DrawWeldModules(GUIStyle wrap)', 1)[1].split('static void DrawWeldModuleRow(', 1)[0]
FEATURES = S.split('internal static WeldFeatures GetWeldFeatures(', 1)[1].split('// The warning follows', 1)[0]
class ModuleFilter(unittest.TestCase):
    def test_layout_safe_filter(self):
        self.assertIn('if (Event.current.type == EventType.Layout)\n            {\n                weldModuleFilter = weldModuleFilterInput.Trim();', UI)
        self.assertIn('GUILayout.TextField(weldModuleFilterInput', UI)
        self.assertIn('r.Name.IndexOf(weldModuleFilter, StringComparison.OrdinalIgnoreCase) >= 0', UI)
        self.assertIn('GUILayout.Button("Clear", GUILayout.ExpandWidth(false))) weldModuleFilterInput = "";', UI)
    def test_all_groups_filtered(self):
        self.assertIn('visibleRows.Where(r => r.Final > 0)', UI)
        self.assertIn('visibleRows.Where(r => r.Final == 0)', UI)
        self.assertIn('foreach (var row in visibleRows) DrawWeldModuleRow(row, false, wrap)', UI)
        self.assertIn('No modules match the filter.', UI)
        self.assertIn('visibleRows.Count + " of " + weldModules.Rows.Count', UI)
    def test_display_only(self):
        self.assertIn('weldModuleFilterInput = weldModuleFilter = "";', S)
        self.assertNotIn('weldModules.Rows.Remove', UI)
        self.assertEqual(UI.split('static void DrawWeldPartModules(', 1)[0].count('WeldModuleIgnoreChanged();'), 1) # clear ignored button only
    def test_runtime_warning_source(self):
        self.assertIn('p.partInfo.title', FEATURES)
        self.assertIn('unmappedModules.Add(m.moduleName + " — " + title + " (" + p.partInfo.name + ")")', FEATURES)
        self.assertIn(r'string.Join("\n  ", unmappedModules.ToArray())', S)
        self.assertIn('!liveUnmappedModules.SetEquals(weldUnmappedModules)', S)
        self.assertIn('WeldWarning(features, removeFunctionality, unmappedModules, sources[0].KeepIVAAndCrew)', S)
if __name__ == '__main__': unittest.main()
