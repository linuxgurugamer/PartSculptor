import unittest
from pathlib import Path
SRC = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
class WeldInventory(unittest.TestCase):
    def test_inventory_capacity(self):
        body = SRC.split('static ConfigNode CreateWeldInventory(',1)[1].split('internal static string RestoreWeldInventory',1)[0]
        self.assertIn('inventories.Sum(m => (long)m.InventorySlots)',body)
        self.assertIn('inventories.Sum(m => (double)m.packedVolumeLimit)',body)
        self.assertIn('ThenByDescending(m => m.packedVolumeLimit)',body)
        self.assertIn('largest.InventorySlots',body)
        self.assertIn('inventory.AddValue("InventorySlots"',body)
        self.assertNotIn('storedParts',body)
    def test_inventory_export_and_preview(self):
        self.assertIn('selectedWeldHatch, sumWeldInventories);',SRC)
        self.assertIn('if (!removeFunctionality) configText = RestoreWeldInventory',SRC)
        self.assertIn('if (welding && !removeWeldFunctionality)',SRC)
        self.assertIn('CreateWeldInventory(sources.Select(source => source.Part), sumInventories)',SRC)
        self.assertIn('sumWeldInventories = false;',SRC)
