import unittest
from pathlib import Path


class RingHelpLinesTests(unittest.TestCase):
    def test_ring_help_has_explicit_sentence_breaks(self):
        source = (Path(__file__).resolve().parents[2] / 'PartSculptor/ProceduralGeometryTool.cs').read_text()
        expected = r"All rings shown; drag any handle to select its ring.\nRed <color=#FF0000>X</color>, blue <color=#4099FF>Z</color>, green <color=#00FF00>Y</color>, yellow <color=#FFFF00>X/Z</color> corners.\nShift-drag side/corner handles to resize proportionally.\nAlt-drag to tilt the ring.\nGreen moves the whole ring in <color=#00FF00>Y</color>.\nEsc/right-click cancels."
        self.assertIn('GUILayout.Label("' + expected + '",', source)


if __name__ == '__main__':
    unittest.main()
