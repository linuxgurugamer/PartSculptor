"""Offline checks for the large-font welding notice and full-width footer."""
import unittest
from pathlib import Path

E = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
BODY = E.split('static void DrawWeldIntroContent(', 1)[1].split('const float PreferredWidth', 1)[0]

class WeldIntroLayout(unittest.TestCase):
    def test_body_font_is_twice_base_size(self):
        self.assertIn('fontSize = 2 * Mathf.Max(16, GUI.skin.label.fontSize)', BODY)
        self.assertIn('text.CalcHeight(new GUIContent(weldIntroText), textWidth)', BODY)
        self.assertIn('GUI.BeginScrollView(viewport', BODY)

    def test_acknowledgment_uses_full_width_separate_row(self):
        self.assertIn('float labelWidth = Mathf.Max(1f, width - checkSize - checkGap);', BODY)
        self.assertIn('fixedWidth = 0f, fixedHeight = 0f', BODY)
        self.assertIn('toggleLabel.CalcHeight(new GUIContent(acknowledgment), labelWidth)', BODY)
        self.assertIn('new Rect(Padding + checkSize + checkGap, toggleY, labelWidth, toggleHeight)', BODY)
        self.assertIn('weldIntroChecked = !weldIntroChecked;', BODY)
        self.assertIn('float toggleY = okY - toggleHeight - 8f;', BODY)
        self.assertLess(BODY.index('GUI.EndScrollView();'), BODY.index('weldIntroChecked = GUI.Toggle'))
        self.assertIn('GUI.enabled = enabled && canAcknowledge && weldIntroChecked && !weldIntroContinue;', BODY)
