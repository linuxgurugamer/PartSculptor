import unittest
from pathlib import Path


class RingHelpColorsTests(unittest.TestCase):
    def test_ring_help_has_colored_axes_and_rich_text(self):
        source = (Path(__file__).resolve().parents[2] / 'PartSculptor/ProceduralGeometryTool.cs').read_text()
        label = source.split('GUILayout.Label("All rings shown;', 1)[1].split(');', 1)[0]
        for color, axis in [('FF0000', 'X'), ('4099FF', 'Z'), ('00FF00', 'Y'), ('FFFF00', 'X/Z')]:
            self.assertIn('<color=#' + color + '>' + axis + '</color>', label)
        self.assertIn('FaceMorphGizmo.HelpLabelStyle()', label)
        shared = (Path(__file__).resolve().parents[2] / 'PartSculptor/FaceMorphGizmo.cs').read_text()
        self.assertIn('new GUIStyle(GUI.skin.label) { wordWrap = true, richText = true }', shared)
