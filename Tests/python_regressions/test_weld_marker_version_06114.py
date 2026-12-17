"""Source checks for the Welded marker's producer version (no KSP runtime)."""
import unittest
from pathlib import Path

R = Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE
E = EXPORT_SOURCE
M = (R / 'PartSculptor/PartSculptor.cs').read_text(encoding='utf-8-sig')

class WeldMarkerVersion(unittest.TestCase):
    def test_generated_marker_records_assembly_version(self):
        build = E.split('static ConfigNode BuildWeldedConfig(', 1)[1].split('const string WeldCommentBegin', 1)[0]
        self.assertIn('weldedMarker.AddValue("name", "Welded");\n            weldedMarker.AddValue("version", CurrentWeldModVersion());', build)
        self.assertIn('typeof(MorphedPartExporter).Assembly.GetName().Version.ToString(4)', E)
        self.assertIn('cfg.AddValue("modVersion", CurrentWeldModVersion());', build)

    def test_marker_loads_config_field_without_restamping_old_exports(self):
        marker = M.split('public partial class Welded: PartModule', 1)[1]
        self.assertIn('[KSPField] public string version = "";', marker)

    def test_edited_marker_normalized_without_reordering(self):
        report = E.split('static string AddWeldReport(', 1)[1].split('static string WeldedText(', 1)[0]
        self.assertIn('else weldedMarker = markers[0];', report)
        self.assertIn('weldedMarker.GetValues("version").Length != 1', report)
        self.assertIn('while (weldedMarker.HasValue("version")) weldedMarker.RemoveValue("version");', report)
        self.assertIn('weldedMarker.AddValue("version", modVersion);', report)
        self.assertLess(report.index('weldedMarker.AddValue("version", modVersion);'), report.index('if (normalizeMarker)\n            {\n                var normalized'))

    def test_report_runs_before_final_write(self):
        export = E.split('internal static string ExportWelded(', 1)[1].split('internal sealed partial class StaticMuWriter', 1)[0]
        self.assertLess(export.index('configText = editedConfig;'), export.index('configText = AddWeldReport('))
        self.assertLess(export.index('configText = AddWeldReport('), export.index('WriteLocalizedPartConfig('))

if __name__ == '__main__':
    unittest.main()
