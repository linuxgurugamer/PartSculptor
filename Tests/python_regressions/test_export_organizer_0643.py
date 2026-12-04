"""Static integration contracts; actual database classification needs KSP."""
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
SRC = (ROOT / 'PartSculptor/MorphedPartExporter.cs').read_text()
HELPER = (ROOT / 'PartSculptor/VABOrganizerHelper.cs').read_text()

class ExportOrganizer(unittest.TestCase):
    def test_builders_classify_after_config_assembly(self):
        for start, end, last in [
            ('internal static string BuildGeneratedConfigText', 'internal static string ExportGenerated', 'fuelConfig.Append'),
            ('static ConfigNode BuildConfig(', 'static void AddNode(', 'source.GetNodes("INTERNAL")'),
            ('static ConfigNode BuildWeldedConfig(', 'static string WeldedText(', 'WeldDefault(cfg, "angularDrag"')]:
            body = SRC.split(start, 1)[1].split(end, 1)[0]
            self.assertGreater(body.index('AddExportOrganizer(cfg)'), body.index(last))
            self.assertNotIn('"landers"', body)
    def test_final_edits_and_fallback(self):
        self.assertEqual(SRC.count('configText = EnsureExportOrganizer(configText);'), 2)
        self.assertIn('SaveGeneratedAssets(primitive,name,EnsureExportOrganizer(cfg),parent)', SRC)
        self.assertIn('VABOrganizerHelper.AddVABOrganizer(cfg)', SRC)
        self.assertIn('VABOrganizerHelper.RemoveVABOrganizer(cfg)', SRC)
        self.assertIn('AddValue("organizerSubcategory", "morphed")', SRC)
        self.assertIn('name = morphed', (ROOT / 'GameData/PartSculptor/Patches/VABOrganizer.cfg').read_text())
    def test_helper_compiled_and_conditional(self):
        self.assertIn('<Compile Include="VABOrganizerHelper.cs" />', (ROOT / 'PartSculptor/PartSculptor.csproj').read_text())
        self.assertIn('VABORGANIZER:NEEDS[VABOrganizer]', HELPER)
        self.assertIn('standardSubcategories.Contains', HELPER)
