from pathlib import Path
import unittest

GIZMO = (Path(__file__).resolve().parents[2] / 'PartSculptor/ScaleGizmo.cs').read_text()

class DirectionalYStretch(unittest.TestCase):
    def test_projected_direction_and_drag_freeze(self):
        self.assertIn('if (draggingAxis < 0 && editorCamera != null && centerVisible)', GIZMO)
        self.assertIn('yHandleSign = side < 0f ? -1 : 1;', GIZMO)
        self.assertIn('direction *= yHandleSign;', GIZMO)

    def test_live_span_and_opposite_anchor(self):
        self.assertIn('Bounds b = filter.sharedMesh.bounds;', GIZMO)
        self.assertIn('dragFixedY = yHandleSign > 0 ? yLower : yUpper;', GIZMO)
        self.assertIn('float actual = yHandleSign > 0 ? yLower : yUpper;', GIZMO)
        self.assertIn('float delta = dragFixedY - actual;', GIZMO)

    def test_connected_tree_translation_only_for_y(self):
        self.assertIn('if (draggingAxis != 1 || module.part == null) return;', GIZMO)
        self.assertIn('while (rootPart.parent != null) rootPart = rootPart.parent;', GIZMO)
        self.assertIn('rootPart.transform.position += module.part.transform.up * delta;', GIZMO)

    def test_cancel_and_drag_restore(self):
        self.assertIn('module.SetGizmoScale(dragStartScale);\n                    RestoreFixedY();', GIZMO)
        self.assertIn('temporaryLockProportions, temporaryLockXZ);\n                RestoreFixedY();', GIZMO)
        self.assertIn('if (i == 1) worldStep *= 2f;', GIZMO)
