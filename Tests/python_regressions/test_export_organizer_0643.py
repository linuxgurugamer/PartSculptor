"""Static integration contracts; actual database classification needs KSP."""
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE, EXPORT_LOCALIZATION
SRC = EXPORT_SOURCE

class ExportOrganizer(unittest.TestCase):
    def test_builders_classify_after_config_assembly(self):
        for start, end, last in [
            ('internal static string BuildGeneratedConfigText', 'internal static string ExportGenerated', 'fuelConfig.Append'),
            ('static ConfigNode BuildConfig(', 'static void AddNode(', 'source.GetNodes("INTERNAL")'),
            ('static ConfigNode BuildWeldedConfig(', 'static string WeldedTextWithFuel(', 'WeldDefault(cfg, "angularDrag"')]:
            body = SRC.split(start, 1)[1].split(end, 1)[0]
            self.assertGreater(body.index('AddExportOrganizer(cfg)'), body.index(last))
            self.assertNotIn('"landers"', body)
    def test_final_edits_and_fallback(self):
        self.assertIn('configText = EnsureExportOrganizer(configText);', SRC)
        self.assertIn('RestoreWeldInventory(PartExportLocalization.EnsureExportOrganizer(edited, RemoveWeldManagedModules), plan.InventoryConfig)', SRC)
        self.assertIn('SaveGeneratedAssets(primitive,name,EnsureExportOrganizer(cfg),parent,', SRC)
        self.assertNotIn('VABOrganizerHelper', SRC)
        self.assertIn('if (IsExportOrganizerNode(node)) cfg.RemoveNode(node);', EXPORT_LOCALIZATION)
        self.assertIn('AddValue("organizerSubcategory", "morphed")', EXPORT_LOCALIZATION)
        self.assertIn('name = morphed', (ROOT / 'GameData/PartSculptor/Patches/VABOrganizer.cfg').read_text())
    def test_helper_compiled_and_conditional(self):
        self.assertNotIn('<Compile Include="VABOrganizerHelper.cs" />', (ROOT / 'PartSculptor/PartSculptor.csproj').read_text())
        self.assertIn('VABORGANIZER:NEEDS[VABOrganizer]', EXPORT_LOCALIZATION)
        self.assertFalse((ROOT / 'PartSculptor/VABOrganizerHelper.cs').exists())
