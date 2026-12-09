"""Offline source checks for scroll-gated welding acknowledgment."""
import unittest
from pathlib import Path

E = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
BODY = E.split('static void DrawWeldIntroContent(', 1)[1].split('const float PreferredWidth', 1)[0]

class WeldIntroScroll(unittest.TestCase):
    def test_scroll_requirement_uses_wrapped_content_and_viewport(self):
        self.assertIn('text.CalcHeight(new GUIContent(weldIntroText), textWidth)', BODY)
        self.assertIn('float maxScrollY = Mathf.Max(0f, textHeight - viewport.height);', BODY)
        self.assertIn('bool needsScroll = maxScrollY > 0f;', BODY)
        self.assertIn('bool canAcknowledge = !needsScroll || weldIntroReachedBottom;', BODY)
        self.assertIn('scrollbar.fixedWidth + scrollbar.margin.left', BODY)

    def test_bottom_latches_after_scroll_position_is_read(self):
        self.assertIn('if (needsScroll && weldIntroScroll.y > 0f && weldIntroScroll.y >= maxScrollY - .5f)\n                weldIntroReachedBottom = true;', BODY)
        self.assertLess(BODY.index('weldIntroScroll = GUI.BeginScrollView'), BODY.index('weldIntroReachedBottom = true;'))
        self.assertNotIn('weldIntroReachedBottom = false;', BODY)

    def test_checkbox_and_clickable_label_and_ok_share_gate(self):
        gate = BODY.index('GUI.enabled = enabled && canAcknowledge && !weldIntroContinue;')
        check = BODY.index('weldIntroChecked = GUI.Toggle')
        label = BODY.index('if (GUI.Button(new Rect(Padding + checkSize')
        okgate = BODY.index('GUI.enabled = enabled && canAcknowledge && weldIntroChecked && !weldIntroContinue;')
        self.assertLess(gate, check)
        self.assertLess(check, label)
        self.assertLess(label, okgate)
        self.assertLess(okgate, BODY.index('const float okWidth'))
        self.assertIn('if (!canAcknowledge) weldIntroChecked = false;', BODY)
        self.assertIn('finally { GUI.enabled = enabled; }', BODY)

    def test_new_notice_resets_scroll_latch(self):
        opened = E.split('static void OpenWeldIntro(', 1)[1].split('static void CloseWeldIntro()', 1)[0]
        closed = E.split('static void CloseWeldIntro()', 1)[1].split('internal static void CloseWeldIntroFor', 1)[0]
        self.assertIn('weldIntroReachedBottom = false;', opened)
        self.assertIn('weldIntroScroll = Vector2.zero;', opened)
        self.assertIn('weldIntroReachedBottom = false;', closed)
