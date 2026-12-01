"""Collider eligibility reference cases and source contracts, not Unity runtime tests."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
S = (ROOT/'PartSculptor/FaceMorphSupport.cs').read_text()

def body_trigger(path, enabled=True, readable=True, convex=True, prefab_solid=False):
    path = path.lower()
    if any(word in path for word in ('airlock', 'ladder', 'hatch', 'trigger', 'surface attach collider')):
        return False
    return enabled and readable and (prefab_solid or (convex and path.rsplit('/',1)[-1] in ('col','collider','collision','meshcollider')))

class ModelBodyCollision530(unittest.TestCase):
    def test_reported_pod_body_and_auxiliaries(self):
        self.assertTrue(body_trigger('model/M1-3/COL'))
        self.assertFalse(body_trigger('model/Airlock/COL'))
        self.assertFalse(body_trigger('model/Ladder'))
        self.assertFalse(body_trigger('model/Surface Attach Collider'))
        self.assertIn('if (c.isTrigger && !IsBodyMeshCollider(c)) continue;', S)
        self.assertIn('!IsAuxiliaryCollision(r.transform)', S)
    def test_prefab_evidence_supports_nonstandard_body_names(self):
        self.assertTrue(body_trigger('model/tankHull', prefab_solid=True))
        self.assertFalse(body_trigger('model/tankHull'))
        self.assertIn('candidates[index].enabled && !candidates[index].isTrigger', S)
    def test_disabled_unreadable_and_unrelated_trigger_excluded(self):
        self.assertFalse(body_trigger('model/COL', enabled=False))
        self.assertFalse(body_trigger('model/COL', readable=False))
        self.assertFalse(body_trigger('model/COL', convex=False))
        self.assertFalse(body_trigger('model/sensor'))
        self.assertIn('!c.enabled || c.sharedMesh == null', S)
    def test_no_force_enable_or_trigger_change(self):
        classifier = S.split('private bool IsBodyMeshCollider',1)[1].split('private void RestoreCopiedPrimitiveColliders',1)[0]
        self.assertNotIn('.isTrigger =', classifier)
        self.assertNotIn('.enabled =', classifier)
        self.assertIn('(!r.collider.isTrigger || r.bodyMeshCollider) && r.originalEnabled', S)
        self.assertIn('if (r.primitive != null) r.collider.enabled = !identity && r.originalEnabled;', S)
    def test_activation_and_hull_fallback_preserved(self):
        self.assertIn('visual.transform.gameObject.activeInHierarchy != collision.transform.gameObject.activeInHierarchy', S)
        self.assertIn('if (hasA && hasB && !together) return false;', S)
        self.assertIn('if (!Settings.GenerateVertexCollisionFallback)', S)
        self.assertIn('registered model-body trigger', S)
        self.assertIn('registered auxiliary (not vertex candidate)', S)

if __name__ == '__main__': unittest.main()
