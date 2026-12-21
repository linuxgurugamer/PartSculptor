"""Source and packaging checks; category rendering requires KSP."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MOD = ROOT / 'GameData/PartSculptor'
SOURCE = (ROOT / 'PartSculptor/Welding/Runtime/KBFilter.cs').read_text()

class WelderIconPaths(unittest.TestCase):
    def test_live_loader_paths(self):
        live = SOURCE.split('public class KBFilter : MonoBehaviour', 1)[1]
        for name in ('welder_button', 'welder_button_selected'):
            self.assertIn('ToolbarControl.LoadImageFromFile', live)
            self.assertIn('"GameData/PartSculptor/PluginData/Icons/' + name + '"', live)
        self.assertNotIn('PartSculptor/Icons/welder_button', SOURCE)

    def test_packaged_images(self):
        for relative in ('welder_button.png', 'welder_button_selected.png',
                         'old/welder_button-old.png', 'old/welder_button_selected-old.png'):
            self.assertFalse((MOD / 'Icons' / relative).exists())
            self.assertEqual((MOD / 'PluginData/Icons' / relative).read_bytes()[:8], b'\x89PNG\r\n\x1a\n')

if __name__ == '__main__':
    unittest.main()
