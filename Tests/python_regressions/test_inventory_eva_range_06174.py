import unittest
from pathlib import Path

from weld_sources import EXPORT_SOURCE
SRC = EXPORT_SOURCE

class InventoryEvaRange(unittest.TestCase):
    def test_obsolete_field_not_exported_or_read(self):
        self.assertNotIn('allowedKerbalEvaDistance', SRC)
        body = SRC.split('static ConfigNode CreateWeldInventory(', 1)[1].split('internal static string RestoreWeldInventory', 1)[0]
        self.assertIn('GameSettings.EVA_INVENTORY_RANGE', body)
        for field in ('InventorySlots', 'packedVolumeLimit', 'massLimit'):
            self.assertIn('inventory.AddValue("' + field + '"', body)
