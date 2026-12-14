"""Source contracts for generator window dragging and inspector layout."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
GEN = (ROOT/'PartSculptor/ProceduralPartGenerator.cs').read_text()
INS = (ROOT/'PartSculptor/VesselInspector.cs').read_text()
CONTROLS = (ROOT/'PartSculptor/PartSculptorControlsWindow.cs').read_text()

class GeneratorWindowLayout0617(unittest.TestCase):
    def test_both_generator_views_drag_after_controls(self):
        draw = GEN.split('void Draw(int id)', 1)[1].split('void DrawShapeThumbnail', 1)[0]
        self.assertEqual(draw.count('GUI.DragWindow()'), 3)
        self.assertNotIn('GUI.DragWindow(new Rect', draw)
        self.assertLess(draw.index('"Cancel"'), draw.index('GUI.DragWindow()', draw.index('"Cancel"')))
        self.assertLess(draw.index('"Close"'), draw.rindex('GUI.DragWindow()'))
    def test_inspector_generator_above_craft_header(self):
        draw = INS.split('void DrawWindow(int id)', 1)[1]
        button = 'GUILayout.Button("Generate procedural part...", GUILayout.Width(250f))'
        self.assertEqual(draw.count(button), 1)
        self.assertLess(draw.index(button), draw.index('"Current craft"'))
        block = draw[draw.index(button):draw.index('"Current craft"')]
        self.assertIn('GUILayoutUtility.GetRect(1f, 1f, GUILayout.ExpandWidth(true))', block)
        self.assertIn('GUI.DrawTexture(separator, Texture2D.whiteTexture)', block)
        self.assertIn('GUI.color = previousColor;', block)
        self.assertLess(draw.index('if (HighLogic.LoadedSceneIsEditor)'), draw.index(button))
    def test_generator_removed_from_controls_only(self):
        self.assertNotIn('Generate procedural part...', CONTROLS)
        self.assertIn('guiName="Generate procedural part..."', GEN)
        self.assertIn('Mathf.Min(250f,', CONTROLS)
