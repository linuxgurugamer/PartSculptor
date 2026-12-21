"""Builder orchestration, safety gates and use of the production exporter."""
import unittest
from weld_sources import ROOT, FILES

B = (ROOT / 'Welding/WeldPlanBuilder.cs').read_text()
RUN = B.split('internal static WeldPlan Build(WeldSession session)', 1)[1].split('static void Error(', 1)[0]


class WeldPlanBuilder073(unittest.TestCase):
    def test_all_stages_in_dependency_order(self):
        stages = ('CreatePartEntries ResolvePartSelection PrepareSources CreateModuleEntries '
                  'ApplyModuleExclusions ProcessModules ProcessTransforms ProcessAnimations '
                  'ProcessEffects ProcessResources ProcessInventory ProcessCrew ProcessAttachments '
                  'CalculateTotals ValidatePlan GenerateConfiguration ValidateConfiguration').split()
        calls = [name + '(session, plan);' for name in stages]
        for call in calls:
            self.assertEqual(RUN.count(call), 1)
        positions = [RUN.index(call) for call in calls]
        self.assertEqual(positions, sorted(positions))

    def test_gates_and_failure(self):
        self.assertLess(RUN.index('HasPendingDecisions(plan)'), RUN.index('else if (plan.HasErrors)'))
        self.assertLess(RUN.index('else if (plan.HasErrors)'), RUN.index('GenerateConfiguration(session, plan);'))
        self.assertIn('plan.State = WeldPlanState.Failed;', RUN)
        self.assertIn('Error(plan, "PLAN001", ex.Message)', RUN)
        self.assertIn('UnityEngine.Debug.LogException(ex)', RUN)
        self.assertIn('session.Revision != plan.SessionRevision', RUN)

    def test_prepare_once_and_no_file_writes(self):
        self.assertEqual(B.count('Exporter.PrepareWeld('), 1)
        self.assertIn('Exporter.PrepareWeld(session.ReferencePart, parts, false', B)
        self.assertIn('Exporter.WeldedTextWithFuel(plan, definition, true)', B)
        self.assertIn('WeldPlanValidator.ValidateConfiguration(session, plan, OrderedParts(plan))', B)
        self.assertIn('Exporter.ValidatePreparedWeld(', (ROOT / 'Welding/WeldPlanValidator.cs').read_text())
        self.assertIn('internal static void ValidatePreparedWeld(ConfigNode finalPart, string configText, string filteredBaseline', FILES['WeldExporter'])
        for forbidden in ('WeldedPartExporter.Export(', 'File.Write', 'Directory.Create', 'SaveWelded('):
            self.assertNotIn(forbidden, B)

    def test_independent_selection_and_module_audit(self):
        self.assertIn('if (plan.HasErrors || HasPendingDecisions(plan)) return;', B)
        self.assertIn('Check(plan, "SOURCE001"', B)
        self.assertIn('plan.Audit = Exporter.GetWeldModuleAudit(', B)
        self.assertIn('foreach (var issue in session.Plan.BuildDiagnostics)', FILES['WeldWindow'])
        self.assertIn('plan.BuildDiagnostics.AddRange(plan.Diagnostics)', B)
