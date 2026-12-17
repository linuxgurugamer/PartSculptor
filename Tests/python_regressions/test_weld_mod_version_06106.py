"""Source-level checks for stamping the weld producer version (no KSP runtime)."""
import unittest
import json
from pathlib import Path

R = Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE
E = EXPORT_SOURCE

class WeldModVersion(unittest.TestCase):
    def test_assembly_version_used(self):
        body = E.split('static string CurrentWeldModVersion()', 1)[1].split('static ConfigNode BuildWeldedConfig', 1)[0]
        self.assertIn('typeof(MorphedPartExporter).Assembly.GetName().Version.ToString(4)', body)

    def test_generated_part_field_and_no_inheritance(self):
        build = E.split('static ConfigNode BuildWeldedConfig(', 1)[1].split('const string WeldCommentBegin', 1)[0]
        self.assertLess(build.index('CopyWeldValues(cfg, sources, removeFunctionality);'), build.index('cfg.AddValue("modVersion", CurrentWeldModVersion());'))
        self.assertLess(build.index('cfg.AddValue("modVersion"'), build.index('cfg.AddNode("MODEL")'))
        skip = E.split('static bool SkipWeldValue(', 1)[1].split('static bool IsNativeEngineEffect', 1)[0]
        self.assertIn('key == "modVersion"', skip)

    def test_preview_and_export_normalized(self):
        report = E.split('static string AddWeldReport(', 1)[1].split('static string WeldedText(', 1)[0]
        self.assertIn('cfg.GetValues("modVersion").Length != 1', report)
        self.assertIn('SetPartDisplayField(text, "modVersion", modVersion)', report)
        export = E.split('internal static string ExportWelded(', 1)[1].split('internal sealed partial class StaticMuWriter', 1)[0]
        self.assertIn('configText = WeldedText(', export)
        self.assertLess(export.index('configText = editedConfig;'), export.index('configText = AddWeldReport('))
        self.assertLess(export.index('configText = AddWeldReport('), export.index('WriteLocalizedPartConfig('))

    def test_version_documents_agree(self):
        version = json.loads((R/'PartSculptor.version').read_text())['VERSION']
        number = '.'.join(str(version[k]) for k in ['MAJOR', 'MINOR', 'PATCH', 'BUILD'])
        self.assertIn('AssemblyVersion("'+number+'")', (R/'PartSculptor/AssemblyVersion.cs').read_text(encoding='utf-8-sig'))
        for folder in [R, R/'GameData/PartSculptor']:
            self.assertEqual((folder/'Version.md').read_text().strip(), number)
            self.assertEqual(json.loads((folder/'PartSculptor.version').read_text())['VERSION'], version)
            self.assertEqual((folder/'Changelog.md').read_text(), (R/'Changelog.md').read_text())

if __name__ == '__main__':
    unittest.main()
