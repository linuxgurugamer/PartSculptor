"""Source contracts for selection, non-writing snapshots and module identity."""
import unittest
from weld_sources import FILES, ROOT

B = (ROOT / 'Welding/WeldPlanBuilder.cs').read_text()
S = FILES['WeldPlan']
D = FILES['WeldDiagnostics']
CAPTURE, FINISH = S.split('internal static List<WeldSource> PrepareWeld(', 1)[1].split('internal static void CompleteWeldSources(', 1)
RECORD = D.split('static void RecordWeldModules(', 1)[1].split('internal static WeldModuleAudit GetWeldModuleAudit(', 1)[0]


class WeldingStages075(unittest.TestCase):
    def test_one_selection_for_window_confirmation_and_plan(self):
        for source, args in ((S, 'session.SelectedParts, weldEligible'), (S, 'session.Candidates'),
                             (FILES['WeldPartSelector'], 'connected'), (B, 'plan.PartLookup.Keys')):
            self.assertIn('ResolveSelection(session, ' + args + ')', source)
        self.assertIn('selectionView = null;', FILES['WeldPartSelector'])
        self.assertIn('resolved.Excluded[p]', FILES['WeldPartSelector'])

    def test_exclusions_before_connectivity_then_pending(self):
        selection = B.split('internal static WeldSelection ResolveSelection(', 1)[1]
        steps = ['Exporter.WeldExclusionReason(', 'session.IncludeCompoundParts == false',
                 'session.IncludeSeparators == false', 'Exporter.ConnectedWeldParts(',
                 'Disconnected from the reference part', 'result.Compounds.Overlaps(result.Connected)',
                 'result.Separators.Overlaps(result.Connected)', 'entry.Reason = reason;',
                 'entry.Action = WeldPartAction.PendingDecision;', 'PLAN008', 'selection.Connected.Count < 2']
        positions = [selection.index(step) for step in steps]
        self.assertEqual(positions, sorted(positions))
        self.assertIn('session.IncludeSeparators = null;', FILES['WeldSession'])

    def test_pending_inputs_do_not_enter_export(self):
        prep = B.split('static void PrepareSources(', 1)[1].split('static void CreateModuleEntries(', 1)[0]
        self.assertIn('OrderedParts(plan, includePending: true)', prep)
        gate = prep.index('if (plan.HasErrors || HasPendingDecisions(plan)) return;')
        self.assertLess(prep.index('plan.PartLookup[source.Part].Source = source'), gate)
        self.assertLess(gate, prep.index('plan.Sources.AddRange(sources)'))

    def test_capture_geometry_and_config_without_filtering(self):
        for token in ('source.RequiresPatchedConfig', 'source.ActiveVariant', 'source.ActiveRenderers',
                      'source.InitialMass', 'source.InitialDryCost', 'GetWeldMorph(model, syncColliders)',
                      'Position = inverse *', 'Rotation = inverse *', 'source.Config = Copy(source.InputConfig)',
                      'source.OriginalModuleSlots = WeldConfigModules(source.InputConfig).ToArray()'):
            self.assertIn(token, CAPTURE)
        for token in ('RemoveNode(', '.SetValue(', 'File.Write', 'ApplySourceInstanceIgnores('):
            self.assertNotIn(token, CAPTURE)
        self.assertIn('if (draft == null) CompleteWeldSources(', CAPTURE)
        self.assertIn('ApplySourceInstanceIgnores(', FINISH)
        self.assertNotIn('source.OriginalModuleSlots =', FINISH)

    def test_audit_preserves_unmatched_and_repeated_instances(self):
        self.assertEqual(RECORD.count('WeldInstanceSlots('), 3)
        self.assertIn('owner.Source.OriginalModuleSlots', RECORD)
        self.assertIn('entry.PatchedConfig = slot.Value;', RECORD)
        self.assertIn('entry.RuntimeModuleIndex = slot.Value.indexInPart;', RECORD)
        self.assertLess(RECORD.index('Select((module, indexInPart)'), RECORD.index('Where(x => x.module != null)'))
        self.assertEqual(RECORD.count('entry.OriginalModuleIndex = extra--;'), 2)
        self.assertIn('if (prepared != null) basis = prepared.InputConfig;', D)
        self.assertIn('if (entry.OriginalConfig != null) continue;', RECORD)
        self.assertIn('entry.OutputConfig = Copy(slot.Value);', RECORD)
        self.assertLess(B.index('plan.Audit = Exporter.GetWeldModuleAudit('), B.index('Exporter.CompleteWeldSources('))
