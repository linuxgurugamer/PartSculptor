"""Plan-backed window integration contracts. See Tests/WeldPlanWindows.md for editor checks."""
import unittest
from weld_sources import WELDED_EXPORT, ROOT, FILES, method

WINDOW = FILES['WeldWindow']
DRAW = method(WINDOW, 'static void DrawWeld(int id)')
PARTS = FILES['WeldPartSelector']
VIEW = FILES['WeldPlan']
EXPORT = FILES['WeldExporter']
DIAG = FILES['WeldDiagnostics']
BUILD = (ROOT / 'Welding/WeldPlanBuilder.cs').read_text()


class WeldPlanWindows(unittest.TestCase):
    def test_snapshot_before_selection(self):
        self.assertLess(DRAW.index('RefreshWeldModules();'), DRAW.index('DrawPartSelection(wrap);'))
        self.assertNotIn('EffectiveWeldSelection()', DRAW)
        rows = method(PARTS, 'static void DrawPartSelection(')
        for item in ('draft.Parts[i]', 'entry.IsReferencePart', 'entry.Selected'):
            self.assertIn(item, rows)
        display = method(PARTS, 'static void RefreshWeldDisplay(')
        self.assertIn('draft.PartLookup.TryGetValue', display)
        self.assertIn('listed ? entry.Reason : WeldOmissionReason', display)
        self.assertIn('plan.IncludedParts.Add(part)', BUILD)

    def test_capabilities_and_modules(self):
        for item in ('draft.Selection.NeedSeparator', 'draft.HasInventory', 'draft.CombinedInventory',
                     'draft.CrewCapacity', 'draft.Hatches', 'draft.HasWheels', 'draft.CanConfigureFuel'):
            self.assertIn(item, WINDOW)
        self.assertNotIn('WeldedPartExporter.WeldInventories(', WINDOW)
        self.assertIn('weldModules => session.Plan?.Audit', FILES['WeldSession'])
        self.assertIn('session.Plan.Modules.Count(', WINDOW)
        self.assertIn('decision.Action', WINDOW)
        self.assertIn('decision.MergeTarget.SourceId', WINDOW)

    def test_diagnostics_have_visible_blocking_reasons(self):
        self.assertIn('foreach (var diagnostic in session.Plan.Diagnostics)', DRAW)
        self.assertIn('diagnostic.Severity != severity', DRAW)
        self.assertIn('yellow && diagnostic.Advanced && !showAdvancedWeldWarnings', DRAW)
        self.assertIn('if (visible.Add(error.Value))', DIAG)
        self.assertIn('RecordDiagnostic("red:module-error:"', DIAG)

    def test_final_values_and_setup_limits(self):
        output = method(VIEW, 'static void ReadWeldOutput(')
        self.assertNotIn('ConfigNode.Parse', output)
        for key in ('DryMass','WetMass','DryCost','TotalCost','CrewCapacity','AttachmentCount',
                    'InventorySlots','InventoryVolume','Resources','ResourceCapacityLiters','FuelSetups'):
            self.assertIn('draft.' + key, output)
        self.assertIn('setup.AvailableLiters - setup.UsedLiters', output)
        self.assertIn('WeldResourceCapacity(plan.Resources)', BUILD)
        self.assertIn('string basis = draft.FuelBasis;', WINDOW)

    def test_preview_and_edit_recovery(self):
        preview = method(WINDOW, 'static void OpenPreview(')
        self.assertIn('session.GetPlan().FinalConfigText ?? session.EditedConfig ?? generated', preview)
        self.assertIn('previewBaseline = session.EditedConfig != null ? session.EditBaseline : generated', preview)
        self.assertIn('if (useGenerated)', WINDOW)
        self.assertIn('session.EditedConfig = null;', WINDOW)
        self.assertIn('Exporter.NormalizeWeldPreview(finalText', BUILD)
        self.assertIn('plan.FinalConfigText, plan.PartTitle', WELDED_EXPORT)

    def test_export_requires_reviewed_and_fresh_approval(self):
        self.assertLess(DRAW.index('acknowledged && draft.CanPreview'), DRAW.index('"Preview config"'))
        self.assertLess(DRAW.index('acknowledged && draft.CanExport'), DRAW.index('"Export welded part"'))
        self.assertIn('draft.SessionRevision == session.Revision', DRAW)
        finish = method(EXPORT, 'static void FinishWeldExport(')
        for guard in ('!reviewed.CanExport', '!fresh.CanExport', 'fresh.FinalConfigText, reviewed.FinalConfigText'):
            self.assertLess(finish.index(guard), finish.index('WeldedPartExporter.Export('))
