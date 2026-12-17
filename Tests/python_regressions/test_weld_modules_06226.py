"""Source regression contracts for the read-only welded module audit."""
import unittest
from pathlib import Path

S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
UI = S.split('static void RefreshWeldModules()', 1)[1].split('static void DrawWeld(int id)', 1)[0]
AUDIT = S.split('internal static WeldModuleAudit GetWeldModuleAudit(', 1)[1].split('static IEnumerable<ConfigNode> WeldConfigModules(', 1)[0]

class WeldModules(unittest.TestCase):
    def test_tab_and_layout(self):
        self.assertIn('Settings, Warnings', S)
        self.assertIn('Fold(Section.ModuleList, "Module list", moduleSummary)) DrawWeldModules(wrap);', S)
        self.assertIn('if (weldTab == WeldTab.Settings) weldModulesDirty = true;', S)
        self.assertIn('Event.current.type == EventType.Layout && (weldModulesDirty', UI)
        self.assertIn('weldModulesRevision != weldRevision', UI)
        self.assertIn('GUILayout.Button("Refresh modules")', UI)

    def test_uses_authoritative_preview_and_edits(self):
        self.assertIn('finalText = weldShowPartModules ? WeldConfigText(instanceStates) : WeldConfigText();', UI)
        self.assertIn('!string.Equals(finalText, savedBaseline, StringComparison.Ordinal)', UI)
        self.assertIn('FinalWeldModuleAuditText(savedConfig, SelectedWeldParts()', UI)
        self.assertIn('EnsureExportOrganizer(edited)', AUDIT)
        self.assertIn('RestoreWeldInventory(text, parts, sumInventories, ignoredInstances)', AUDIT)

    def test_all_source_representations(self):
        self.assertIn('LoadOriginalConfig(part, new ExportPlan())', AUDIT)
        self.assertIn('effective.Any(UsesReStockWeldModel)', AUDIT)
        self.assertIn('WeldModuleCounts(loaded)', AUDIT)
        self.assertIn('part.Modules.Cast<PartModule>()', AUDIT)
        self.assertIn('configured.Keys.Union(patched.Keys).Union(live.Keys)', AUDIT)
        self.assertIn('Math.Max(chosen, Math.Max(', AUDIT)
        self.assertIn('row.Additional += total - chosen', AUDIT)
        self.assertIn('else row.Excluded += total', AUDIT)

    def test_final_includes_generated_and_conditional_modules(self):
        self.assertIn('foreach (ConfigNode module in WeldConfigModules(cfg))', AUDIT)
        self.assertIn('++row.Final', AUDIT)
        self.assertIn('if (module.name != "MODULE") ++row.Conditional', AUDIT)
        self.assertIn('row.Source + row.Additional == 0', UI)
        self.assertIn('some source instances merged, replaced or omitted', UI)
        self.assertIn('visibleRows.Where(r => r.Final > 0)', UI)
        self.assertIn('visibleRows.Where(r => r.Final == 0)', UI)

    def test_failed_preview_is_not_false_omission(self):
        self.assertIn('finalText = null; weldModulesError = ex.Message;', UI)
        self.assertIn('GetWeldModuleAudit(weldCandidates.Where', UI)
        self.assertIn('if (weldModules.HasFinal)', UI)
        self.assertIn('Source modules (final status unknown)', UI)
        self.assertIn('report.HasFinal = true;', AUDIT)
        self.assertIn('Loaded/live modules are still listed as additional.', AUDIT)

if __name__ == '__main__': unittest.main()
