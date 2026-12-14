"""Source-level checks for full-window dragging (not an in-game UI test)."""
import unittest
from pathlib import Path

SOURCE = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
DRAW = SOURCE.split('static void DrawWeld(int id)', 1)[1].split('// Re-scan the physical vessel', 1)[0]

class WeldWindowDrag(unittest.TestCase):
    def test_full_window_drag(self):
        self.assertEqual(DRAW.count('GUI.DragWindow();'), 1)
        self.assertNotIn('GUI.DragWindow(new Rect', DRAW)

    def test_controls_and_resize_before_drag(self):
        drag = DRAW.index('GUI.DragWindow();')
        for control in ('DrawWeldResizeGrip();', 'GUI.SelectionGrid(', 'GUILayout.EndScrollView();', 'GUILayout.EndArea();', '"Close"'):
            self.assertLess(DRAW.index(control), drag)
        self.assertTrue(DRAW.rstrip().endswith('GUI.DragWindow();\n        }'))
        resize = SOURCE.split('static void DrawWeldResizeGrip()', 1)[1].split('static void ApplyWeldResize()', 1)[0]
        self.assertIn('GUIUtility.hotControl = control;', resize)
        self.assertIn('e.Use();', resize)

if __name__ == '__main__': unittest.main()
