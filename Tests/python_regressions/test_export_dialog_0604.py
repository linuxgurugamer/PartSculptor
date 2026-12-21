"""Source contracts for the fixed, reachable export action row."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
from weld_sources import method, EXPORT_SOURCE
SRC = EXPORT_SOURCE
from weld_sources import FILES
WINDOW = FILES['MorphedPartExportWindow']
DRAW = method(WINDOW, 'static void Draw(int id)')

class ExportDialog0604(unittest.TestCase):
    def test_window_fits_entire_screen(self):
        for fragment in ('Screen.width - 2f * ScreenMargin', 'Screen.height - 2f * ScreenMargin',
                         'Screen.width - ScreenMargin - window.width', 'Screen.height - ScreenMargin - window.height'):
            self.assertIn(fragment, WINDOW)
        self.assertGreaterEqual(WINDOW.count('FitWindowToScreen();'), 3)
        self.assertNotIn('KeepPartiallyVisible', WINDOW)

    def test_entire_form_scrolls_but_actions_do_not(self):
        self.assertEqual(DRAW.count('GUILayout.BeginScrollView('), 1)
        self.assertEqual(DRAW.count('GUILayout.EndScrollView();'), 1)
        body = DRAW.split('GUILayout.BeginScrollView(', 1)[1].split('GUILayout.EndScrollView();', 1)[0]
        for fragment in ('GUILayout.TextField', 'choice.Remove = GUILayout.Toggle', 'plan.FreezeEffects = GUILayout.Toggle',
                         'plan.DropSections = GUILayout.Toggle', 'plan.RemoveIVA = GUILayout.Toggle', 'GUILayout.Label(status, style)'):
            self.assertIn(fragment, body)
        footer = DRAW.split('GUILayout.EndArea();', 1)[1]
        self.assertIn('window.height - FooterHeight + 5f', footer)
        self.assertIn('GUI.Button(exportRect,', footer)
        self.assertIn('GUI.Button(closeRect, "Close")', footer)
        self.assertIn('window.height - TitleHeight - FooterHeight', DRAW)

    def test_export_validation_and_close_remain_independent(self):
        gate = DRAW.index('GUI.enabled = enabled && error == null && plan != null && plan.BlockReason == null;')
        export = DRAW.index('GUI.Button(exportRect,')
        write = DRAW.index('owner.ExportCurrentPart(partName, plan, editedConfig, editBaseline)')
        restore = DRAW.index('finally { GUI.enabled = enabled; }')
        close = DRAW.index('GUI.Button(closeRect, "Close")')
        self.assertLess(gate, export)
        self.assertLess(export, write)
        self.assertLess(write, restore)
        self.assertLess(restore, close)
        self.assertIn('Close();', DRAW[close:])
        self.assertIn('owner = null;', method(WINDOW, 'internal static void Close()'))

    def test_scroll_reset_and_title_drag(self):
        self.assertIn('bodyScroll = Vector2.zero;', WINDOW)
        self.assertIn('bodyScroll.y = float.MaxValue;', DRAW)
        self.assertIn('GUI.DragWindow(new Rect(0f, 0f, window.width, TitleHeight));', DRAW)
