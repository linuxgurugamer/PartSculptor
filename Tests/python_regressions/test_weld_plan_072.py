"""Source contracts for the central plan and its window integration."""
import unittest
from weld_sources import ROOT, FILES

PLAN = (ROOT / 'Welding/WeldPlan.cs').read_text()
WINDOW = FILES['WeldWindow']
BUILDER = (ROOT / 'Welding/WeldPlanBuilder.cs').read_text()
AUDIT = FILES['WeldDiagnostics']


class WeldPlan072(unittest.TestCase):
    def test_collection_identity(self):
        for member in ('Parts', 'PartLookup', 'Modules', 'Resources', 'Transforms',
                       'Attachments', 'Animations', 'Effects', 'Diagnostics'):
            self.assertRegex(PLAN, r'internal readonly [^;]+ ' + member + r' = new [^;]+;')

    def test_error_counts(self):
        self.assertIn('int ErrorCount => Diagnostics.Count(d => d.Severity == WeldSeverity.Error)', PLAN)
        self.assertIn('int WarningCount => Diagnostics.Count(d => d.Severity == WeldSeverity.Warning)', PLAN)
        self.assertIn('int errors = session.Plan.ReviewErrorCount;', WINDOW)

    def test_ready_contract(self):
        self.assertIn('CanExport => State == WeldPlanState.Ready && !HasErrors && !string.IsNullOrEmpty(FinalConfigText);',
                      ' '.join(PLAN.split()))
        self.assertIn('SessionRevision != currentRevision', PLAN)
        self.assertIn('session.Plan.UpdateState(session.Revision, weldModules.HasFinal)', WINDOW)
        self.assertIn('!session.Plan.CanExport', WINDOW)
        self.assertIn('? WeldPlanState.Ready : WeldPlanState.Building', PLAN)

    def test_saved_edits_preserve_generated_part(self):
        capture = BUILDER.index('plan.GeneratedConfig = generated')
        edits = BUILDER.index('finalText = Exporter.FinalWeldModuleAuditText')
        self.assertLess(capture, edits)
        self.assertLess(edits, BUILDER.index('plan.FinalConfigText = finalText;'))
        self.assertIn('ReferenceEquals(finalText, context.Plan.GeneratedConfigText)', AUDIT)
        self.assertIn('plan.FinalConfigText = null;', BUILDER)
