"""Offline source contracts and independent axial profile reference cases.
Unity collider cooking, component registration, and flight physics require KSP.
"""
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
SUPPORT = (ROOT/'PartSculptor/FaceMorphSupport.cs').read_text()
PHYSICS = (ROOT/'PartSculptor/ProceduralSurfacePhysics.cs').read_text()
MAIN = (ROOT/'PartSculptor/PartSculptor.cs').read_text()

class RingCollisionSections0533(unittest.TestCase):
    def test_three_ring_profile(self):
        # Widened lower ring, neutral upper/middle rings. A whole convex
        # hull joins the widest ring directly to the top, skipping middle.
        rings = [(0., 1.), (.1, 2.), (.5, 1.), (.9, 1.), (1., 1.)]
        def radius(y):
            for (a, ra), (b, rb) in zip(rings, rings[1:]):
                if a <= y <= b:
                    return ra + (rb-ra)*(y-a)/(b-a)
            raise AssertionError(y)
        for y in (.5, .7, .9, 1.):
            self.assertEqual(radius(y), 1.)
        self.assertGreater(2. + (1.-2.)*(.5-.1)/(1.-.1), radius(.5))
        self.assertEqual(len(rings)-1, 4)
        self.assertIn('for (int band = 0; band <= cuts.Count; ++band)', SUPPORT)
        self.assertIn('sections.Add(edited);', SUPPORT)

    def test_shared_boundaries_and_native_heights(self):
        self.assertIn('result.Surface.NativeY.Add(p.y);', SUPPORT)
        self.assertIn('if (y < lo - epsilon || y > hi + epsilon) continue;', SUPPORT)
        self.assertIn('NativeY.Add(NativeY[a] * w.x + NativeY[b] * w.y + NativeY[c] * w.z);', PHYSICS)
        self.assertIn('float.NegativeInfinity', SUPPORT)
        self.assertIn('float.PositiveInfinity', SUPPORT)
        self.assertIn('if (highY - lowY <= epsilon || before.Count == 0) continue;', SUPPORT)

    def test_preflight_even_without_individual_edits(self):
        self.assertIn('if (edits.Count == 0 && rings.Count == 0) return true;', SUPPORT)
        self.assertIn('return NeutralRingProfile(rings) || PrepareRingCollisions(surfaces, rings, out error);', SUPPORT)
        self.assertIn('ProceduralConvexHull.TryPair(before, after, out original, out edited, true)', SUPPORT)
        self.assertIn('RawConvexBudget(r, meshRings)', SUPPORT)
        self.assertIn('MeshRings(r, rings, edits)', SUPPORT)
        self.assertIn('FaceLimit = 252', SUPPORT)
        self.assertIn('!UseRingSections(r, rings)', SUPPORT)

    def test_private_compound_lifecycle(self):
        self.assertIn('r.vertexCollider = RingCollisionMesh(r, sections[0]', SUPPORT)
        self.assertIn('RemoveRingColliders(r, sections.Count - 1);', SUPPORT)
        self.assertIn('else RemoveRingColliders(r);', SUPPORT)
        self.assertIn('RemoveGeneratedCollision(r);\n                RemoveRingColliders(r);', SUPPORT)
        self.assertIn('collider.sharedMesh.name.StartsWith(RingColliderPrefix, StringComparison.Ordinal)', SUPPORT)
        self.assertIn('c.sharedMesh = null;', SUPPORT)
        self.assertIn('if (old != null) UnityEngine.Object.Destroy(old);', SUPPORT)

    def test_stock_states_and_nonconvex_path(self):
        self.assertIn('r.collider.convex && r.originalEnabled && !IsAuxiliaryCollision(r.transform)', SUPPORT)
        self.assertIn('c.isTrigger = r.collider.isTrigger;', SUPPORT)
        self.assertIn('c.enabled = r.collider.enabled;', SUPPORT)
        self.assertIn('c.sharedMaterial = r.collider.sharedMaterial;', SUPPORT)
        self.assertIn('if (faceMorph != null) faceMorph.SyncRingColliderStates();', MAIN)
        self.assertIn('r.collider.sharedMesh = r.vertexCollider != null ? r.vertexCollider : r.instance;', SUPPORT)

    def test_vertex_volume_uses_sections(self):
        self.assertIn('shape.RingBaselineVolume += original.Volume();', SUPPORT)
        self.assertIn('shape.RingEditedVolume += edited.Volume();', SUPPORT)
        self.assertIn('lowVolume = shape.RingBaselineVolume;', SUPPORT)
        self.assertIn('highVolume = shape.RingEditedVolume;', SUPPORT)
        self.assertIn('if (!PrepareRingCollisions(surfaces, rings, out error)) return false;', SUPPORT)
