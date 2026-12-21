"""Source-level integration checks; live config parsing and KSP require game tests."""
from pathlib import Path
import unittest
P = Path(__file__).resolve().parents[2] / 'PartSculptor'
HOST = (P/'FuelSwitchConfigurator/FuelSwitchConfigurator.cs').read_text()
UI = (P/'FuelSwitchConfigurator/EditorUi.cs').read_text()
from weld_sources import EXPORT_PATHS, EXPORT_SOURCE
EXPORT = EXPORT_SOURCE + '\n' + EXPORT_PATHS
CONTROL = (P/'PartSculptorControlsWindow.cs').read_text()
class FuelConfigExport(unittest.TestCase):
    def test_paths_and_full_part(self):
        self.assertIn('GameData/PartSculptor/Exported_Patches', HOST)
        self.assertIn('PartSculptor/ExportedParts', EXPORT)
        self.assertIn('Copy(source.partInfo.partConfig, "PART")', EXPORT)
        self.assertIn('source.GetPartGameDataFilePath()', EXPORT)
        self.assertIn('WriteLocalizedPartConfig(temporary, name, text.ToString()', EXPORT)
        self.assertIn('GUILayout.Button("Export")', UI)
    def test_craft_mode(self):
        self.assertIn('GUILayout.Button("Fuel Switch Configs"', CONTROL)
        self.assertIn('OpenForSculptedPart(this)', CONTROL)
        self.assertIn('editor.sculptedMode && i == (int)EditorPane.Generate', UI)
        self.assertIn('GUILayout.Button("Save for Sculpted part")', UI)
        self.assertIn('if (sculptedMode) return;', HOST)
        self.assertIn('pendingSculptedMode = sculpted', HOST)
        self.assertIn('if (sculptedMode) throw new InvalidOperationException', HOST)
    def test_persistence_and_independent_fuel(self):
        self.assertIn('[KSPField(isPersistant = true)] public string sculptedFuelSnapshot', CONTROL)
        self.assertIn('[KSPField(isPersistant = true)] public string sculptedFuelBlocks', CONTROL)
        self.assertIn('SnapshotSerializer.DecodeSnapshot(owner.sculptedFuelSnapshot)', HOST)
        self.assertIn('SnapshotSerializer.EncodeSnapshot(CaptureEdit())', HOST)
        self.assertIn('owner.sculptedFuelSnapshot = owner.sculptedFuelBlocks = ""', HOST)
        self.assertIn('ApplySavedSculptedFuel(part, cfg, name);', EXPORT)
        self.assertIn('"FuelTankTypes.cfg"', EXPORT)
        self.assertIn('Ambiguous fuel switch module', HOST)
        self.assertIn('subtype.SetValue("tankType", prefix + tank.Substring', HOST)
        self.assertIn('Saved sculpted fuel configuration; export the individual part first', EXPORT)
if __name__ == '__main__': unittest.main()
