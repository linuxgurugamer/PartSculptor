"""Weld cache integration contracts. Live editor cases are in Tests/WeldCache.md."""
import unittest
from weld_sources import ROOT, FILES, method

SESSION = (ROOT / 'Welding/WeldSession.cs').read_text()
LIVE = (ROOT / 'Welding/WeldLiveState.cs').read_text()
WINDOW = FILES['WeldWindow']
STATE = FILES['WeldSession']
SELECT = FILES['WeldPartSelector']
EXPORT = FILES['WeldExporter']
DIAG = FILES['WeldDiagnostics']


class WeldCache(unittest.TestCase):
    def test_single_cache_owner(self):
        get = method(SESSION, 'internal WeldPlan GetPlan(')
        self.assertIn('forceRefresh || Plan == null || Plan.SessionRevision != Revision', get)
        self.assertIn('Plan.State == WeldPlanState.Stale', get)
        self.assertIn('Plan = WeldPlanBuilder.Build(this);', get)
        self.assertIn('return Plan;', get)
        self.assertNotIn('Invalidate()', get)
        calls = [p for p in ROOT.rglob('*.cs') if 'WeldPlanBuilder.Build(' in p.read_text(encoding='utf-8-sig', errors='replace')]
        self.assertEqual(calls, [ROOT / 'Welding/WeldSession.cs'])

    def test_visual_changes_keep_plan(self):
        tabs = WINDOW.split('weldTab = requestedWeldTab.Value;', 1)[1].split('string[] tabLabels =', 1)[0]
        self.assertIn('requestedAdvancedWeldWarnings', tabs)
        for call in ('Invalidate(', 'RequestWeldRefresh(', 'weldModulesDirty =', 'GetPlan('):
            self.assertNotIn(call, tabs)
        self.assertIn('reviewedPlan != session.Plan', WINDOW)
        self.assertIn('reviewedNameError != error', WINDOW)
        self.assertIn('session.GetPlan(forceWeldRefresh)', DIAG)
        self.assertIn('forceWeldRefresh = false;', DIAG)

    def test_options_and_selections(self):
        self.assertIn('referencePart = value;\n                Invalidate();', SESSION)
        self.assertIn('!previousSelection.SetEquals(session.SelectedParts)', SELECT)
        self.assertIn('session.Invalidate()', method(SELECT, 'static void UpdateWeldSelection('))
        for setting in ('PartName = inputName', 'PartTitle = newTitle', 'UseOriginalConfig = configSource',
                        'FuelSwitchConfig = blocks', 'FreezeSolarPanels = freeze', 'IncludeSeparators = separatorChoice',
                        'IncludeCompoundParts = choice', 'SelectedHatch = hatch'):
            after = WINDOW.split('session.' + setting, 1)[1]
            self.assertIn('session.Invalidate();', after[:210], setting)
        self.assertIn('session.SumInventories = choice == 1;\n                            WeldModuleIgnoreChanged();', WINDOW)
        self.assertIn('session.Invalidate();', method(STATE, 'static void WeldModuleIgnoreChanged('))

    def test_editor_notifications_and_live_changes(self):
        for event in ('OnAnyEditorShipModified', 'OnAnyEditorPartPlaced'):
            self.assertIn('WeldedPartExportWindow.MarkWeldDirty()', method(FILES['PartSculptor'], 'static void ' + event + '('))
        self.assertIn('session.Invalidate();', method(STATE, 'internal static void MarkWeldDirty('))
        self.assertIn('session.RefreshLiveState()', SELECT)
        self.assertIn('previous != null && !sample.Matches(previous)', SESSION)
        self.assertIn('if (changed) Invalidate();', SESSION)
        for marker in ('deployable.deployState', '"animTime"', 'B9PartSwitchSupport.SelectedSubtype(module)',
                       'WeldVariantName(module)', 'sculptor.GizmoScale', 'node.localScale', 'node.localRotation',
                       'node.localPosition', 'node.gameObject.activeSelf', 'filter.sharedMesh', 'resource.amount',
                       'resource.maxAmount', 'node.attachedPart', 'inventory.packedVolumeLimit'):
            self.assertIn(marker, LIVE)
        self.assertIn('Welding\\WeldLiveState.cs', (ROOT / 'PartSculptor.csproj').read_text())

    def test_preview_uses_cached_generated_basis(self):
        preview = method(EXPORT, 'static string WeldConfigText(')
        self.assertLess(preview.index('RefreshWeldCache()'), preview.index('session.GetPlan()'))
        self.assertIn('return current.GeneratedConfigText;', preview)
        self.assertNotIn('BuildWeldedConfigText(', preview)
        self.assertIn('previewWeldRevision != session.Revision', WINDOW)

    def test_every_export_forces_validation(self):
        self.assertEqual(WINDOW.count('FinishWeldExport();'), 2)
        finish = method(EXPORT, 'static void FinishWeldExport(')
        checks = ('reviewed.SessionRevision != session.Revision', 'session.GetPlan(forceRefresh: true)',
                  'session.RefreshLiveState()', '!fresh.CanExport', 'fresh.FinalConfigText, reviewed.FinalConfigText',
                  'WeldedPartExporter.Export(')
        positions = [finish.index(token) for token in checks]
        self.assertEqual(positions, sorted(positions))
        self.assertIn('weldConfirmationRevision != session.Revision', WINDOW)
