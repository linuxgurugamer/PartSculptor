"""Source contract and independent reference checks for PG Shift-drag."""
import unittest
from pathlib import Path

UI = (Path(__file__).resolve().parents[2]/'PartSculptor/ProceduralGeometryTool.cs').read_text()

class RingUniformDrag0532(unittest.TestCase):
    def test_modifier_and_center_handle(self):
        self.assertIn('KeyCode.LeftShift', UI)
        self.assertIn('KeyCode.RightShift', UI)
        self.assertIn('bool uniform = ShiftHeld() && !vertical;', UI)
        self.assertIn('else if (uniform && i != 4)', UI)
        self.assertIn('dragUniform = uniform && nearest != 4;', UI)

    def test_projected_uniform_drag(self):
        self.assertIn('expanded.Width *= 1f + step;', UI)
        self.assertIn('expanded.Depth *= 1f + step;', UI)
        self.assertIn('ScaleRingUniform(originalRing, 1f + delta)', UI)
        for direction in [(60,0),(-60,0),(0,40),(0,-40),(60,40),(-60,-40)]:
            for delta in [-.25,.5]:
                displacement = tuple(x*delta for x in direction)
                recovered = sum(a*b for a,b in zip(direction, displacement))/sum(x*x for x in direction)
                self.assertAlmostEqual(recovered, delta)

    def test_common_limits_preserve_aspect_ratio(self):
        self.assertIn('Mathf.Max(0.1f / ring.Width, 0.1f / ring.Depth)', UI)
        self.assertIn('Mathf.Min(4f / ring.Width, 4f / ring.Depth)', UI)
        self.assertIn('ring.Width *= factor;', UI)
        self.assertIn('ring.Depth *= factor;', UI)
        for w,d in [(1,1),(2,1),(.1,4),(4,.5)]:
            for requested in [-1,.5,1,2,100]:
                factor = max(max(.1/w,.1/d), min(min(4/w,4/d), requested))
                self.assertAlmostEqual(w*factor/(d*factor),w/d)
                self.assertGreaterEqual(min(w*factor,d*factor),.1-1e-7)
                self.assertLessEqual(max(w*factor,d*factor),4+1e-7)

    def test_existing_commit_path_and_tilt_precedence(self):
        drag = UI.split('private bool UpdateHandlesInternal',1)[1]
        self.assertLess(drag.index('if (dragTilt)'), drag.index('else if (dragUniform)'))
        self.assertLess(drag.index('else if (dragUniform)'), drag.index('else if (!dragVertical && dragging >= 5)'))
        self.assertIn('rings[dragRingIndex] = previewRing;', drag)
        self.assertIn('if (changed) Commit(rings);', drag)
