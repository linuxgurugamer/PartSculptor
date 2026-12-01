"""Endpoint ring source contracts and independent profile/volume references.
Unity mesh cooking and C# execution require an in-game test.
"""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
BUILDER = (ROOT/'PartSculptor/ProceduralMeshBuilder.cs').read_text()
UI = (ROOT/'PartSculptor/ProceduralGeometryTool.cs').read_text()
SUPPORT = (ROOT/'PartSculptor/FaceMorphSupport.cs').read_text()
MAIN = (ROOT/'PartSculptor/PartSculptor.cs').read_text()


def knots(rings):
    # Explicit cap replaces the implicit unit cap, not an extra layer.
    points = {0.: (1., 1.), 1.: (1., 1.)}
    points.update({y: (w, d) for y, w, d in rings})
    return sorted(points.items())


def sample(y, rings):
    pts = knots(rings)
    y = max(0., min(1., y))
    for (a, p), (b, q) in zip(pts, pts[1:]):
        if y <= b:
            f = (y-a)/(b-a)
            return tuple(x+(z-x)*f for x, z in zip(p, q))


def volume(rings):
    pts = knots(rings)
    return sum((b-a)*(2*w*d+w*e+v*d+2*v*e)/6
               for (a,(w,d)),(b,(v,e)) in zip(pts, pts[1:]))


class RingEndpoints0536(unittest.TestCase):
    def test_endpoint_drag_and_numeric_validation(self):
        self.assertIn('r.Height < 0f || r.Height > 1f', BUILDER)
        self.assertIn('(i > 0 && r.Height - last < 0.015f)', BUILDER)
        self.assertIn('dragRingIndex == 0 ? 0f', UI)
        self.assertIn('module.ProceduralRings.Count - 1 ? 1f', UI)
        self.assertIn('previewRing.Height = 1f;', UI)
        self.assertIn('previewRing.Height != originalRing.Height', UI)
        self.assertIn('0%-100%, minimum separation 1.5%', MAIN)

    def test_top_cap_shrinks_without_original_diameter_lip(self):
        rings = [(1., .5, .5)]
        self.assertEqual(sample(1., rings), (.5, .5))
        self.assertEqual(sample(0., rings), (1., 1.))
        self.assertAlmostEqual(sample(.999, rings)[0], .5005)
        self.assertEqual(sample(1.001, rings), (.5, .5))
        self.assertIn('if (t >= 1f) return upper;', BUILDER)
        self.assertIn('float nextX = i == rings.Count ? upper.Width', BUILDER)

    def test_bottom_and_interior_legacy_profiles(self):
        self.assertEqual(sample(0., [(0.,2.,2.),(.5,1.,1.)]),(2.,2.))
        self.assertEqual(sample(.75, [(0.,2.,2.),(.5,1.,1.)]),(1.,1.))
        self.assertEqual(sample(1., [(.99,.5,.5)]),(1.,1.))
        self.assertEqual(sample(.99, [(.99,.5,.5)]),(.5,.5))
        self.assertIn('if (t <= 0f) return lower;', BUILDER)
        self.assertIn('if (end <= start) continue;', BUILDER)

    def test_integrated_endpoint_volume(self):
        self.assertAlmostEqual(volume([(1.,.5,.5)]),7/12)
        self.assertAlmostEqual(volume([(0.,2.,2.)]),7/3)
        self.assertAlmostEqual(volume([(0.,.5,.5),(1.,.5,.5)]),.25)
        self.assertAlmostEqual(volume([(0.,2.,2.),(.5,1.,1.),(1.,1.,1.)]),5/3)
        self.assertIn('w0 = lower.Width, d0 = lower.Depth', BUILDER)
        self.assertIn('float w1 = i == rings.Count ? upper.Width', BUILDER)

    def test_endpoint_does_not_create_collision_band_or_mesh_cut(self):
        self.assertIn('if (ring.Height == 0f || ring.Height == 1f) continue;',BUILDER)
        self.assertIn('if (ring.Height > 0f && ring.Height < 1f) cuts.Add(ring);',SUPPORT)
        self.assertIn('band <= cuts.Count',SUPPORT)
        self.assertIn('band == cuts.Count ? float.PositiveInfinity',SUPPORT)
        self.assertIn('p = ApplyRingProfile(p, profile);',SUPPORT)

    def test_endpoint_axial_node_pose_and_size(self):
        self.assertIn('TryGetEndFace(node, out endFace)',SUPPORT)
        self.assertIn('EndProfile(proceduralRings, endFace == 1)',SUPPORT)
        self.assertIn('ApplyRingProfile(original.position, cap)',SUPPORT)
        self.assertIn('ApplyRingProfile(original.originalPosition, cap)',SUPPORT)
        self.assertIn('n.x / cap.Width - cap.TiltX * n.y',SUPPORT)
        self.assertIn('Mathf.Lerp(bottom.Width, top.Width, t) * cap.Width',SUPPORT)
        self.assertIn('Mathf.Lerp(bottom.Depth, top.Depth, t) * cap.Depth',SUPPORT)
