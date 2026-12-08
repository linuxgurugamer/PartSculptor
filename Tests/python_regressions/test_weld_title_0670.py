"""Source contracts for the editable weld title. KSP runtime checks are manual."""
import unittest
from pathlib import Path
R = Path(__file__).resolve().parents[2]
E = (R/'PartSculptor/MorphedPartExporter.cs').read_text()
M = (R/'PartSculptor/WeldedPartsWindow.cs').read_text()
P = (R/'PartSculptor/PartSculptor.cs').read_text(encoding='utf-8-sig')

class WeldTitle0670(unittest.TestCase):
    def test_separate_field_and_default(self):
        self.assertIn('static string weldTitle = "";', E)
        self.assertIn('weldTitle = "Welded " + (string.IsNullOrWhiteSpace(anchor.partInfo.title) ? name : anchor.partInfo.title);', E)
        self.assertIn('GUILayout.TextField(weldTitle, titleStyle)', E)
        self.assertIn('weldTitle = newTitle;\n                ++weldRevision;', E)
        self.assertIn('titleError == null && (!hasFunctionality || confirmWeldWarning)', E)
        self.assertIn('string.IsNullOrWhiteSpace(title) ? "Part title must not be empty." : null', E)
    def test_title_propagation_and_validation(self):
        self.assertIn('SelectedWeldParts(), name, weldTitle, removeWeldFunctionality, weldUseOriginalConfig', E)
        self.assertIn('SelectedWeldParts(), name, weldTitle, savedConfig, savedBaseline', E)
        self.assertIn('cfg.AddValue("title", WeldTitleConfigValue(title, name, out encodedTitle));', E)
        self.assertIn('ValidateWeldTitleConfig(previewText, name, weldTitle)', E)
        self.assertIn('ValidateWeldTitleConfig(configText, name, title);', E)
        self.assertEqual(E.count('string titleError = WeldTitleError(title); if (titleError != null) throw new ArgumentException(titleError);'), 2)
    def test_cfg_safe_exact_title_encoding_and_loading(self):
        self.assertIn(".TrimEnd('=').Replace('+', '-').Replace('/', '_')", E)
        self.assertIn("encoded.Replace('-', '+').Replace('_', '/').PadRight", E)
        self.assertIn('if (encodedTitle != null) weldedMarker.AddValue(WeldTitleEncodedKey, encodedTitle);', E)
        self.assertIn('[KSPField] public string encodedPartTitle = "";', P)
        self.assertIn('part.title = MorphedPartExporter.DecodeWeldTitle(part.title, marker.encodedPartTitle);', M)
        self.assertIn('Title = MorphedPartExporter.DecodeWeldTitle(MorphedPartExporter.ResolveExportLocalization(folder, cfg.GetValue("title") ?? name), encodedTitle)', M)
        self.assertIn('Change the part title in the welding window, not in the config preview.', E)
