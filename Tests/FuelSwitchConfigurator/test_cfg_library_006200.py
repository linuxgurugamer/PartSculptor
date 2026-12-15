"""Offline checks for the persistent CFG library and unchanged JSON sharing."""
import unittest
from source_layout import SOURCES, ROOT

P = SOURCES['PresetManager']

class ConfigLibrary(unittest.TestCase):
    def test_library_uses_cfg_not_json(self):
        self.assertIn('GameData/PartSculptor/PluginData/FuelPresets.cfg', P)
        self.assertIn('const string LibraryNode = "PARTSCULPTOR_FUEL_PRESETS";', P)
        self.assertIn('ConfigNode.Parse(text)', P)
        self.assertIn('string text = ConfigEmitter.NodeText(root);', P)
        self.assertIn('WritePresetFile(PresetLibraryPath(), presetDiskText, text);', P)
        self.assertIn('text == null ? new FuelPreset[0] : DecodeLibrary(text)', P)
        self.assertIn('string text = EncodeLibrary(entries);', P)
        self.assertNotIn('StockPreset(', P)
        self.assertNotIn('stockDefaultsInitialized', P)

    def test_nested_group_round_trip_fields(self):
        for key in ('PRESET', 'SETUP', 'RESOURCE'):
            self.assertIn(f'AddNode("{key}")', P)
            self.assertIn(f'GetNodes("{key}")', P)
        for key in ('name', 'category', 'group', 'weight', 'fill'):
            self.assertIn(f'AddValue("{key}",', P)
            self.assertIn(f', "{key}")', P)
        self.assertIn('Fmt(fuel.weight)', P)
        self.assertIn('Fmt(fuel.fill)', P)
        self.assertIn('SafeConfigValue(preset.name)', P)
        self.assertIn('ValidatePresetDocument(doc);', P)

    def test_json_sharing_remains_compatible(self):
        self.assertIn('JsonUtility.ToJson(doc, true)', P)
        self.assertIn('JsonUtility.FromJson<PresetDocument>(text)', P)
        self.assertIn('string text = EncodePresets(all ?', P)
        self.assertIn('FuelSwitchConfiguratorPresets', P)

if __name__ == '__main__':
    unittest.main()
