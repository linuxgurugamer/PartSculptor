"""Source contracts for the pre-export omission confirmation."""
import unittest
from pathlib import Path
SRC = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
class WeldConfirmation(unittest.TestCase):
    def test_export_requires_confirmation(self):
        draw = SRC.split('static void DrawWeld(int id)', 1)[1].split('static Dictionary<Part, string> CollectWeldOmissions()', 1)[0]
        self.assertIn('requestedWeldConfirmation = true;', draw)
        self.assertIn('if (weldOmissions.Count == 0)', draw)
        self.assertIn('FinishWeldExport();', draw)
        confirm = SRC.split('static void DrawWeldConfirmation(int id)', 1)[1].split('internal static void Open(', 1)[0]
        self.assertIn('"Continue welding"', confirm)
        self.assertIn('FinishWeldExport();', confirm)
        self.assertIn('MorphedPartExporter.ExportWelded(', SRC.split('static void FinishWeldExport()',1)[1].split('static void DrawWeldConfirmation',1)[0])
        self.assertIn('"Cancel"', confirm)
        self.assertIn('weldConfirmationRevision != weldRevision', confirm)
        self.assertIn('current.Any(pair =>', confirm)
    def test_hidden_parts_are_listed(self):
        collect = SRC.split('static Dictionary<Part, string> CollectWeldOmissions()', 1)[1].split('static void DrawWeldConfirmation', 1)[0]
        self.assertIn('ConnectedWeldParts(weldAnchor, vessel, true)', collect)
        self.assertIn('WeldExclusionReason(p)', collect)
        self.assertIn('weldSelection.Contains(p)', collect)
        self.assertNotIn('HideWeldCandidate', collect)
