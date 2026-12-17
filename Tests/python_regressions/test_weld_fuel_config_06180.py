"""Source integration checks; Unity/KSP behavior requires in-game verification."""
from pathlib import Path
import unittest
P=Path(__file__).resolve().parents[2]/'PartSculptor'
HOST=(P/'FuelSwitchConfigurator/FuelSwitchConfigurator.cs').read_text()
UI=(P/'FuelSwitchConfigurator/EditorUi.cs').read_text()
from weld_sources import EXPORT_SOURCE
EXPORT=EXPORT_SOURCE
LOAD=(P/'WeldedRuntimeLoader.cs').read_text()
class WeldFuel(unittest.TestCase):
    def test_weld_context_and_save(self):
        self.assertIn('openLabel = "Open Fuel Switch Configurator"', EXPORT)
        self.assertIn('GUILayout.Button(openLabel, actionStyle', EXPORT)
        self.assertIn('GUILayout.Button("Save for Welded part")',UI)
        self.assertIn('editor.sculptedMode = editor.weldedMode = editor.externalImport = editor.dropInConfig = true;',HOST)
        self.assertIn('saveWeldedFuel(blocks, SnapshotSerializer.EncodeSnapshot(CaptureEdit()))',HOST)
        self.assertIn('IsEditingWeldFuel) return;',EXPORT)
        self.assertIn('editor.originalVolumeCap = editor.tankVolumeLiters = editor.setups.Max',HOST)
    def test_pending_export(self):
        self.assertIn('weldFuelBlocks = blocks; weldFuelSnapshot = savedSnapshot; weldFuelBasis = basis;',EXPORT)
        self.assertIn('ValidateWeldFuelBasis();',EXPORT)
        self.assertIn('freezeWeldSolar, weldFuelBlocks, keepWeldIVAAndCrew, includeWeldSeparators, weldIgnoredModules, weldIgnoredInstances)',EXPORT)
        self.assertIn('tanks = ApplyWeldFuelBlocks(cfg, fuelBlocks, name, removeFunctionality, subassemblyOnly);',EXPORT)
        self.assertIn('foreach (ConfigNode tank in fuelTanks)',EXPORT)
        self.assertIn('CloseWeldedFuelEditor();',EXPORT)
    def test_safeguards(self):
        self.assertIn('Multiple independent fuel switch modules cannot be safely edited together.',HOST)
        self.assertIn('index-bound cargo bays or thrust providers',EXPORT)
        self.assertIn('if (subassemblyOnly && tanks.Length != 0)',EXPORT)
        self.assertIn('File.Exists(Path.Combine(destination, "FuelTankTypes.cfg"))',LOAD)
if __name__=='__main__': unittest.main()
