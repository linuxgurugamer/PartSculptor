"""Source contracts for the pre-export omission confirmation."""
import unittest
from weld_sources import EXPORT_SOURCE, FILES, ROOT, method
SRC = EXPORT_SOURCE
class WeldConfirmation(unittest.TestCase):
    def test_export_requires_confirmation(self):
        draw = SRC.split('static void DrawWeld(int id)', 1)[1].split('static Dictionary<Part, string> CollectWeldOmissions()', 1)[0]
        self.assertIn('requestedWeldConfirmation = true;', draw)
        self.assertIn('if (weldOmissions.Count == 0)', draw)
        self.assertIn('FinishWeldExport();', draw)
        confirm = SRC.split('static void DrawWeldConfirmation(int id)', 1)[1].split('internal static void Open(', 1)[0]
        self.assertIn('"Continue welding"', confirm)
        self.assertIn('FinishWeldExport();', confirm)
        self.assertIn('WeldedPartExporter.Export(', SRC.split('static void FinishWeldExport()',1)[1].split('static void DrawWeldConfirmation',1)[0])
        self.assertIn('"Cancel"', confirm)
        self.assertIn('weldConfirmationRevision != session.Revision', confirm)
        self.assertIn('current.Any(pair =>', confirm)
    def test_hidden_parts_are_listed(self):
        collect = method(FILES['WeldPartSelector'], 'static Dictionary<Part, string> CollectWeldOmissions()')
        resolve = method((ROOT / 'Welding/WeldPlanBuilder.cs').read_text(), 'internal static WeldSelection ResolveSelection(')
        self.assertIn('ConnectedWeldParts(session.ReferencePart, vessel, true)', collect)
        self.assertIn('WeldPlanBuilder.ResolveSelection(session, connected)', collect)
        self.assertIn('Exporter.WeldExclusionReason(part, session.FreezeSolarPanels)', resolve)
        self.assertIn('!session.SelectedParts.Contains(part)', resolve)
        self.assertIn('result.Excluded[part] = reason', resolve)
        self.assertIn('string reason = resolved.Excluded[p];', collect)
        self.assertIn('omitted[p] = title + " — " + reason;', collect)
        self.assertNotIn('HideWeldCandidate', collect + resolve)
