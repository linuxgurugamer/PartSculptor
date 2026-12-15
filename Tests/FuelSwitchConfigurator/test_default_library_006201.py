"""Source-level checks for separation of shipped defaults and user presets."""
import unittest
from source_layout import SOURCES, ROOT

P = SOURCES['PresetManager']

class DefaultPresetLibrary(unittest.TestCase):
    def test_only_defaults_distributed(self):
        folder = ROOT / 'GameData/PartSculptor/PluginData'
        self.assertFalse((folder / 'FuelPresets.cfg').exists())
        self.assertTrue((folder / 'DefaultFuelPresets.cfg').is_file())
        self.assertEqual((folder / 'DefaultFuelPresets.cfg').read_text().count('    PRESET\n'), 4)

    def test_load_defaults_only_when_user_file_absent(self):
        reload = P.split('public void ReloadPresets()', 1)[1].split('void CommitPresets(', 1)[0]
        self.assertIn('string path = PresetLibraryPath();', reload)
        self.assertIn('string userText = File.Exists(path) ? ReadPresetFile(path) : null;', reload)
        self.assertIn('string text = userText;', reload)
        self.assertIn('if (userText == null)', reload)
        self.assertIn('string defaultsPath = DefaultPresetLibraryPath();', reload)
        self.assertIn('if (File.Exists(defaultsPath)) text = ReadPresetFile(defaultsPath);', reload)
        self.assertIn('text == null ? new FuelPreset[0] : DecodeLibrary(text)', reload)
        self.assertIn('presetDiskText = userText;', reload)

    def test_all_saves_target_user_library(self):
        commit = P.split('void CommitPresets(', 1)[1].split('static PresetSetup MakePresetSetup', 1)[0]
        self.assertIn('string text = EncodeLibrary(entries);', commit)
        self.assertIn('WritePresetFile(PresetLibraryPath(), presetDiskText, text);', commit)
        self.assertIn('presetDiskText = text;', commit)
        self.assertNotIn('DefaultPresetLibraryPath', commit)
        self.assertIn('if (expected == null) File.Move(temp, path);', P)
        self.assertIn('if (!File.Exists(path) || ReadPresetFile(path) != expected)', P)
        self.assertNotIn('WritePresetFile(DefaultPresetLibraryPath()', P)

if __name__ == '__main__': unittest.main()
