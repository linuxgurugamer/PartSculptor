"""Static source contracts for invalid body-lift node references and early diagnostics."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
E = (ROOT/'PartSculptor/MorphedPartExporter.cs').read_text()
S = (ROOT/'PartSculptor/PartSculptor.cs').read_text(encoding='utf-8-sig')
VALIDATE = E.split('static string ValidateWeldBodyLiftAttachment(',1)[1].split('static string AddWeldReport(',1)[0]
MARKER = S.split('public class Welded: PartModule',1)[1].split('public partial class ModulePartSculptor',1)[0]
class WeldBodyLift(unittest.TestCase):
    def test_removed_stack_node_disables_restriction(self):
        for token in ('cfg.GetValues(field)', 'references.Length == 1', 'cfg.HasValue(prefix + id)', 'PartDisplayFields(text, field).Reverse()', 'text.Remove(line.Index, line.Length)', 'SetPartDisplayField(text, restriction, "False")'):
            self.assertIn(token, VALIDATE)
    def test_retained_node_and_prefixed_id(self):
        self.assertIn('id.Substring(prefix.Length)', VALIDATE)
        self.assertIn('if (valid)', VALIDATE)
        self.assertIn('references[0] == id ? text : SetPartDisplayField(text, field, id)', VALIDATE)
        self.assertIn('references.Length == 0 && !WeldBool(cfg, restriction, false)', VALIDATE)
    def test_both_preview_and_save_use_validation(self):
        report = E.split('static string AddWeldReport(',1)[1].split('static string WeldedText(',1)[0]
        self.assertIn('ValidateWeldBodyLiftAttachment(text, cfg)', report)
        self.assertIn('return AddWeldReport(text.ToString(), sources, removeFunctionality);', E)
        self.assertIn('configText = AddWeldReport(configText, sources, removeFunctionality);', E)
        self.assertIn('Body lift attachment restriction cleared:', E)
    def test_early_logging_not_dependent_on_ready(self):
        early = MARKER.split('private void LogWeldStartup(',1)[1].split('private void SampleWeldFlight()',1)[0]
        for token in ('LogWeldStartup("marker OnLoad")','LogWeldStartup("marker OnStart")','part.bodyLiftOnlyAttachName','part.bodyLiftOnlyUnattachedLift','part.attachNodes','ScaleDebug.Info(part, "weld-flight"'):
            self.assertIn(token,early)
        self.assertNotIn('FlightGlobals.ready',early)
        self.assertNotIn('part.packed',early)
        self.assertNotIn('part.bodyLiftOnlyAttachName =',early)
