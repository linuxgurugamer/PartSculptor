import unittest
from pathlib import Path
from weld_sources import EXPORT_SOURCE, ROOT
SRC = EXPORT_SOURCE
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
        self.assertIn('plan.InventoryConfig != null',SRC)
        self.assertIn('RestoreWeldInventory(PartExportLocalization.EnsureExportOrganizer(edited, RemoveWeldManagedModules), plan.InventoryConfig)',SRC)
        self.assertIn('if (!session.RemoveFunctionality && !WeldInstanceIgnores.IsTypeIgnored(WeldRules.InventoryModuleName, session.IgnoredModules))',SRC)
        self.assertIn('previewText = WeldedPartExporter.RestoreWeldInventory(previewText, session.GetPlan().InventoryConfig)',SRC)
        self.assertIn('cfg.AddNode(Copy(plan.InventoryConfig))',SRC)
        settings = (ROOT / 'Welding/WeldSettings.cs').read_text()
        self.assertIn('session.SaveAsSubassembly = defaultDestination == "Subassembly";',settings)
        self.assertIn('(defaultInventory == "Rule" && WeldRules.MergeInventory)',settings)
        self.assertIn('session.ApplyDefaults();',SRC)
        self.assertIn('session.ApplyDefaults(weldRequiresPatchedConfig);',SRC)
