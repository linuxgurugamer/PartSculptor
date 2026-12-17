"""Source-level checks for original-config weld report filtering."""
import unittest
from pathlib import Path
SRC = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
REPORT = SRC.split('static string WeldReport(', 1)[1].split('static string AddWeldReport(', 1)[0]
class WeldReport0668(unittest.TestCase):
    def test_warning_writer_stays_inside_its_method(self):
        writer = SRC.split('static void WriteWeldWarningComments(', 1)[1].split('static string WeldReport(', 1)[0]
        self.assertNotIn('MorphedPartExportWindow.reportWarnings', writer)
        self.assertRegex(writer, r'var parts = sources[.]Select[^;]+;\s+bool useOriginalConfig = sources')
        self.assertTrue(writer.rstrip().endswith('writeLines("RED", red);\n        }'))
        self.assertIn('if (MorphedPartExportWindow.reportWarnings) WriteWeldWarningComments(comment, sources, removeFunctionality);', REPORT)
    def test_original_ignores_runtime_inventory(self):
        self.assertIn('bool useOriginalConfig = sources[0].UseOriginalConfig;', REPORT)
        self.assertIn('var runtime = useOriginalConfig ? new Dictionary<string, int>(StringComparer.Ordinal) :', REPORT)
        self.assertIn('configured.Keys.Union(runtime.Keys)', REPORT)
        self.assertIn('WeldConfigModules(original)', REPORT)
        self.assertIn('string counts = useOriginalConfig ? " (configured: " + configCount + ")" :', REPORT)
    def test_patched_diagnostics_remain(self):
        self.assertIn('else\n                {\n                    comment("Potentially problematic modules (selected config and live diagnostics):");', REPORT)
        self.assertIn('part.Modules.Cast<PartModule>()', REPORT)
        self.assertIn('[live-only diagnostic]', REPORT)
        self.assertIn('comment(useOriginalConfig ? "  None detected in original configs."', REPORT)
    def test_original_comments_and_final_inventory_remain(self):
        self.assertIn('if (start >= 0) comment("  " + line);', REPORT)
        self.assertIn('finalConfig.nodes.Cast<ConfigNode>()', REPORT)
        self.assertIn('configText = AddWeldReport(configText, sources, removeFunctionality);', SRC)
        self.assertIn('return AddWeldReport(text.ToString(), sources, removeFunctionality);', SRC)
if __name__ == '__main__': unittest.main()
