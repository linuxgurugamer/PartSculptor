"""Source integration and independent barycentric mapping reference cases."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
SUPPORT = (ROOT/'PartSculptor/FaceMorphSupport.cs').read_text()
MAIN = (ROOT/'PartSculptor/PartSculptor.cs').read_text()


def weighted(points, weights):
    return tuple(sum(p[i]*w for p,w in zip(points,weights)) for i in range(3))


def add(a,b): return tuple(x+y for x,y in zip(a,b))
def sub(a,b): return tuple(x-y for x,y in zip(a,b))


class SurfaceAttachmentFollow(unittest.TestCase):
    def test_procedural_capture_before_topology_rebuild(self):
        edit = MAIN.split('private bool TrySetProceduralGeometry(',1)[1].split('private void RefreshProceduralResources()',1)[0]
        self.assertLess(edit.index('CaptureSurfaceAttachments()'), edit.index('if (!module.faceMorph.SetProceduralGeometry('))
        self.assertIn('surfaceMotions: surfaceMotions',edit)

    def test_mapping_uses_native_coordinates_and_visible_triangles(self):
        self.assertIn('!Visible(r) || r.filter.sharedMesh != r.instance',SUPPORT)
        self.assertIn('surface.Base.Add(before ? p : r.vertices[i])', SUPPORT)
        self.assertIn('surface.Edited.Add(before ? r.vertices[i] : p)', SUPPORT)
        self.assertIn('NativePoint = hit.Point + hit.Delta, BeforeSurface = hit.Point',SUPPORT)
        self.assertIn('surface.TryClosest(motion.NativePoint, out hit)',SUPPORT)
        self.assertIn('hit.Point + hit.Delta - motion.BeforeSurface',SUPPORT)
        self.assertIn('hit.DistanceSquared > 1e-6f',SUPPORT)

    def test_face_morph_translation_after_parent_and_stack_moves(self):
        apply = SUPPORT.split('internal void Apply(MorphFace bottom, MorphFace top, bool moveAttachments,',1)[1].split('internal void Dispose()',1)[0]
        self.assertLess(apply.index('CaptureSurfaceAttachments(stationaryConnectedChild)'),apply.index('RebuildTopology('))
        self.assertLess(apply.index('if (!moveAttachments) return;'),apply.index('SurfaceAttachmentDeltas(surfaceMotions)'))
        self.assertLess(apply.index('foreach (AttachedChildMotion motion in childMotions)'),apply.index('foreach (var motion in surfaceDeltas)'))
        self.assertIn('motion.Key.transform.position += part.transform.TransformVector(motion.Value)',apply)
        self.assertIn('motion.Key == stationaryConnectedChild',apply)

    def test_scale_uses_one_delta_and_load_does_not_capture(self):
        apply = MAIN.split('void Apply(bool moveNeighbours, bool moveChildren,',1)[1]
        self.assertIn('var surfaceMotions = editor && moveChildren && !preserveNativeForeignNodes',apply)
        self.assertLess(apply.index('faceMorph.CaptureSurfaceAttachments()'),apply.index('model.localScale ='))
        self.assertIn('if (stackAttached) continue;',apply)
        self.assertIn('surfaceFallback[child] = delta;',apply)
        self.assertIn('!surfaceDeltas.TryGetValue(fallback.Key, out delta)',apply)
        self.assertIn('delta = fallback.Value;',apply)
        self.assertIn('bool editor = HighLogic.LoadedSceneIsEditor && moveNeighbours;',apply)
        self.assertIn('!HighLogic.LoadedSceneIsEditor',SUPPORT.split('internal List<SurfaceAttachmentMotion> CaptureSurfaceAttachments',1)[1])

    def test_reference_ring_widen_and_shrink_with_offset(self):
        old = [(1,0,0),(1,1,0),(1,0,1)]
        new = [(2,0,0),(1,1,0),(2,0,2)]
        w = (.5,.25,.25)
        contact = weighted(old,w)
        offset = (.1,.02,0)
        child = add(contact,offset)
        newcontact = weighted(new,w)
        moved = add(child,sub(newcontact,contact))
        for x,y in zip(sub(moved,newcontact),offset): self.assertAlmostEqual(x,y)
        for x,y in zip(add(moved,sub(contact,newcontact)),child): self.assertAlmostEqual(x,y)

    def test_reference_native_anchor_survives_triangle_subdivision(self):
        old = [(1,0,0),(1,2,0),(1,0,2)]
        native = weighted(old,(.5,.25,.25))
        split = [old[0],(1,1,0),(1,0,1)]
        self.assertEqual(native,weighted(split,(0,.5,.5)))
        # Same native point maps to a locally widened/vertex-edited surface.
        edited = [(1,0,0),(2,1,0),(1.5,0,1)]
        newcontact = weighted(edited,(0,.5,.5))
        self.assertEqual(sub(newcontact,native),(.75,0,0))


if __name__=='__main__': unittest.main()
