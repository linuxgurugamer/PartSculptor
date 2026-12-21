"""Source contracts for the editable weld title. KSP runtime checks are manual."""
import unittest
from pathlib import Path
R = Path(__file__).resolve().parents[2]
from weld_sources import WELDED_EXPORT, EXPORT_SOURCE
E = EXPORT_SOURCE
M = (R/'PartSculptor/Welding/UI/WeldedPartsWindow.cs').read_text()
P = (R/'PartSculptor/PartSculptor.cs').read_text(encoding='utf-8-sig')

class WeldTitle0670(unittest.TestCase):
    def test_separate_field_and_default(self):
        self.assertIn('session.PartTitle = "";', E)
        self.assertIn('session.PartTitle = "Welded " + (string.IsNullOrWhiteSpace(anchor.partInfo.title) ? session.PartName : anchor.partInfo.title);', E)
        self.assertIn('GUILayout.TextField(session.PartTitle, titleStyle)', E)
        self.assertRegex(E, r'session.PartTitle = newTitle;\s+session.Invalidate\(\);')
        self.assertIn('RecordDiagnostic("red:title", titleError)', E)
        self.assertIn('acknowledged && draft.CanExport', E)
        self.assertIn('string.IsNullOrWhiteSpace(title) ? "Part title must not be empty." : null', E)
    def test_title_propagation_and_validation(self):
        self.assertIn('string name = plan.PartName, title = plan.PartTitle', E)
        self.assertIn('plan.FinalConfigText, plan.PartTitle, displayDescription', WELDED_EXPORT)
        self.assertIn('cfg.AddValue("title", WeldTitleConfigValue(title, name, out encodedTitle));', E)
        self.assertIn('ValidateWeldTitleConfig(previewText, session.PartName, session.PartTitle)', E)
        self.assertIn('ValidateWeldTitleConfig(configText, name, title);', E)
        self.assertIn('ValidateWeldTitleConfig(edited, plan.PartName, plan.PartTitle)', E)
    def test_cfg_safe_exact_title_encoding_and_loading(self):
        self.assertIn(".TrimEnd('=').Replace('+', '-').Replace('/', '_')", E)
        self.assertIn("encoded.Replace('-', '+').Replace('_', '/').PadRight", E)
        self.assertIn('if (encodedTitle != null) weldedMarker.AddValue(WeldTitleEncodedKey, encodedTitle);', E)
        self.assertIn('[KSPField] public string encodedPartTitle = "";', P)
        self.assertIn('part.title = WeldedPartExporter.DecodeWeldTitle(part.title, marker.encodedPartTitle);', M)
        self.assertIn('Title = WeldedPartExporter.DecodeWeldTitle(PartExportLocalization.ResolveExportLocalization(folder, cfg.GetValue("title") ?? name), encodedTitle)', M)
        self.assertIn('Change the part title in the welding window, not in the config preview.', E)
