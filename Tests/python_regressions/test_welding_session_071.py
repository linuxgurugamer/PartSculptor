"""Integration contracts for the session-backed weld window and module snapshots."""
import re
import unittest
from weld_sources import ROOT, FILES

DATA = ROOT / 'Welding'
SESSION = (DATA / 'WeldSession.cs').read_text()
PLAN = (DATA / 'WeldPlan.cs').read_text()
BUILDER = (DATA / 'WeldPlanBuilder.cs').read_text()
MODULE = (DATA / 'WeldModulePlan.cs').read_text()
WINDOW = FILES['WeldWindow']
DIAG = FILES['WeldDiagnostics']


class SessionIntegration(unittest.TestCase):
    def test_session_reset_and_invalidation(self):
        self.assertIn('session = new WeldSession();', FILES['WeldSession'])
        self.assertIn('Revision++;', SESSION)
        self.assertIn('Plan.State = WeldPlanState.Stale;', SESSION)
        self.assertIn('SessionRevision = session.Revision', BUILDER)
        self.assertIn('Plan = WeldPlanBuilder.Build(this)', SESSION)
        self.assertIn('session.GetPlan(forceWeldRefresh)', DIAG)
        self.assertNotIn('WeldPlanBuilder.Build(', DIAG)
        self.assertNotRegex(SESSION, r'\b(Rect|Vector2|WeldTab|GUIStyle)\b')

    def test_no_parallel_selection_or_option_fields(self):
        source = '\n'.join(FILES.values())
        for field in ('weldAnchor weldCandidates weldSelection weldTitle removeWeldFunctionality '
                      'weldUseOriginalConfig weldAsSubassembly selectedWeldHatch sumWeldInventories '
                      'freezeWeldSolar weldFuelBlocks keepWeldIVAAndCrew includeWeldSeparators '
                      'includeWeldCompounds weldIgnoredModules weldIgnoredInstances weldRevision').split():
            self.assertNotRegex(source, r'\b' + field + r'\b')

    def test_identity_survives_filtering(self):
        self.assertIn('if (!sourceIds.ContainsKey(part)) sourceIds.Add(part, sourceIds.Count + 1)', SESSION)
        self.assertNotIn('sourceIds.Clear()', SESSION)
        for owner in ('WeldWindow', 'WeldPartSelector'):
            self.assertIn('session.AddCandidate(candidate)', FILES[owner])
        self.assertIn('SourceId = session.RegisterSource(part)', BUILDER)
        self.assertIn('Selected = session.SelectedParts.Contains(part)', BUILDER)
        self.assertIn('plan.PartLookup[source.Part].Source = source', BUILDER)

    def test_original_slots_and_independent_copies(self):
        body = DIAG.split('static void RecordWeldModules(', 1)[1].split('internal static WeldModuleAudit GetWeldModuleAudit(', 1)[0]
        self.assertLess(body.index('WeldConfigModules(basis)'), body.index('entry.OriginalModuleIndex = index++'))
        self.assertLess(BUILDER.index('CreateModuleEntries(session, plan);'), BUILDER.index('ApplyModuleExclusions(session, plan);'))
        self.assertIn('session.Exclusions.Omits(', BUILDER)
        self.assertIn('entry.OriginalConfig = slot.Value;', body)
        self.assertEqual(body.count('entry.OutputConfig = Copy(slot.Value);'), 2)
        self.assertIn('entry.RuntimeModule = slot.Value.module;', body)
        self.assertIn('owner.Modules.Add(entry);', body)
        self.assertIn('context.Plan.Modules.Add(entry);', body)
        self.assertIn('Action == WeldModuleAction.Retain || Action == WeldModuleAction.Convert', MODULE)
        self.assertIn('foreach (ConfigNode child in source.nodes) result.AddNode(Copy(child))', FILES['PartExportUtilities'])

    def test_shared_diagnostics(self):
        self.assertIn('session.Plan.Diagnostics', WINDOW)
        self.assertIn('session.Plan.TryModuleError(partRow.Part', WINDOW)
        self.assertIn('!item.AffectedParts.Any(p => p.IsReferencePart)', DIAG)
        self.assertIn('foreach (var part in diagnostic.AffectedParts) part.Diagnostics.Add(diagnostic);', PLAN)
        self.assertIn('foreach (var module in diagnostic.AffectedModules) module.Diagnostics.Add(diagnostic);', PLAN)
        self.assertIn('!d.ModuleDetail && d.Severity == WeldSeverity.Error', PLAN)
