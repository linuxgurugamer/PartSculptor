"""Source regression contracts for the read-only welded module audit."""
import unittest
from pathlib import Path

from weld_sources import ROOT, EXPORT_SOURCE
S = EXPORT_SOURCE
BUILDER = (ROOT / 'Welding/WeldPlanBuilder.cs').read_text()
UI = S.split('static void RefreshWeldModules()', 1)[1].split('static void DrawWeld(int id)', 1)[0]
AUDIT = S.split('internal static WeldModuleAudit GetWeldModuleAudit(', 1)[1].split('static IEnumerable<ConfigNode> WeldConfigModules(', 1)[0]

class WeldModules(unittest.TestCase):
    def test_tab_and_layout(self):
        self.assertIn('Settings, Warnings', S)
        self.assertIn('Fold(Section.ModuleList, "Module list", moduleSummary)) DrawWeldModules(wrap);', S)
        self.assertNotIn('if (weldTab == WeldTab.Settings) weldModulesDirty = true;', S)
        self.assertNotIn('if (weldTab == WeldTab.Weld) weldModulesDirty = true;', S)
        self.assertIn('RequestWeldRefresh();', UI)
        self.assertIn('Event.current.type == EventType.Layout && (weldModulesDirty', ' '.join(S.split()))
        self.assertIn('weldModulesRevision != session.Revision', S)
        self.assertIn('GUILayout.Button("Refresh modules")', UI)

    def test_uses_authoritative_preview_and_edits(self):
        self.assertIn('var draft = session.GetPlan(forceWeldRefresh);', UI)
        self.assertIn('!string.Equals(finalText, session.EditBaseline, StringComparison.Ordinal)', BUILDER)
        self.assertIn('FinalWeldModuleAuditText(session.EditedConfig, plan)', BUILDER)
        self.assertIn('PartExportLocalization.EnsureExportOrganizer(edited, RemoveWeldManagedModules)', AUDIT)
        self.assertIn('RestoreWeldInventory(PartExportLocalization.EnsureExportOrganizer(edited, RemoveWeldManagedModules), plan.InventoryConfig)', AUDIT)

    def test_all_source_representations(self):
        self.assertIn('PartConfigLoader.LoadOriginal(part)', AUDIT)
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
        self.assertIn('weldModulesError = draft.BuildDiagnostics.FirstOrDefault', UI)
        self.assertIn('GetWeldModuleAudit(session.Candidates.Where', BUILDER)
        self.assertIn('if (weldModules.HasFinal)', UI)
        self.assertIn('Source modules (final status unknown)', UI)
        self.assertIn('report.HasFinal = true;', AUDIT)
        self.assertIn('Loaded/live modules are still listed as additional.', AUDIT)

if __name__ == '__main__': unittest.main()
