"""Static help style, axis coloring and background integration checks."""
from pathlib import Path
import unittest

SRC = Path(__file__).resolve().parents[2] / 'PartSculptor'
MORPH = (SRC / 'FaceMorphGizmo.cs').read_text()
PG = (SRC / 'ProceduralGeometryTool.cs').read_text()
STRETCH = (SRC / 'ScaleGizmo.cs').read_text()

class GizmoHelpConsistency(unittest.TestCase):
    def test_all_help_uses_label_font_and_rich_text(self):
        self.assertIn('new GUIStyle(GUI.skin.label) { wordWrap = true, richText = true }', MORPH)
        self.assertIn('GUIStyle style = HelpLabelStyle();', MORPH)
        self.assertIn('FaceMorphGizmo.HelpLabelStyle());', PG)
        self.assertIn('FaceMorphGizmo.DrawHelpBox(helpRect,', STRETCH)

    def test_stretch_and_morph_color_individual_axes(self):
        self.assertIn(r'@"\b[XYZ]\b"', MORPH)
        self.assertIn('match.Value == "X" ? "FF0000"', MORPH)
        self.assertIn('match.Value == "Y" ? "00FF00" : "4099FF"', MORPH)
        self.assertIn('message = ColorHelpAxes(message);', MORPH)
        self.assertIn('Alt = tilt (Y displacement)', MORPH)
        self.assertIn('FaceMorphGizmo.ColorHelpAxes(', STRETCH)
        self.assertIn('<color=#FFFF00>X/Z</color>', PG)

    def test_pg_background_uses_same_renderer_and_removes_skin_overlay(self):
        self.assertIn('DrawHelpBackground(bounds, textStyle);', MORPH)
        self.assertIn('panelColor.a = Mathf.Clamp01(ScaleUserSettings.MorphTipOpacity);', MORPH)
        self.assertIn('GUI.DrawTexture(bounds, Texture2D.whiteTexture);', MORPH)
        self.assertLess(PG.index('FaceMorphGizmo.DrawHelpBackground(panel,'), PG.index('GUILayout.BeginArea(panel, FaceMorphGizmo.WithoutHelpBackground(GUI.skin.box));'))
        self.assertIn('finally { GUI.color = previousColor; }', MORPH)
