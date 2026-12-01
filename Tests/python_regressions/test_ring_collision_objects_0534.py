"""Source checks for independent section objects; Unity cooking requires KSP."""
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
SOURCE = (ROOT/'PartSculptor/FaceMorphSupport.cs').read_text()

class RingColliderObjects0534(unittest.TestCase):
    def test_one_component_per_generated_object(self):
        method = SOURCE.split('private void ApplyRingColliders',1)[1].split('internal void SyncRingColliderStates',1)[0]
        self.assertIn('new GameObject(RingColliderObjectPrefix + (i + 1))',method)
        self.assertIn('sectionObject.AddComponent<MeshCollider>()',method)
        self.assertNotIn('r.transform.gameObject.AddComponent<MeshCollider>()',method)
        self.assertIn('sectionObject.transform.SetParent(r.transform, false)',method)
        for prop, value in [('localPosition','Vector3.zero'),('localRotation','Quaternion.identity'),('localScale','Vector3.one')]:
            self.assertIn('sectionObject.transform.'+prop+' = '+value,method)

    def test_layer_tag_and_stock_state(self):
        self.assertIn('sectionObject.layer = r.collider.gameObject.layer;',SOURCE)
        self.assertIn('sectionObject.tag = r.collider.gameObject.tag;',SOURCE)
        self.assertIn('c.gameObject.layer = r.collider.gameObject.layer;',SOURCE)
        self.assertIn('c.gameObject.tag = r.collider.gameObject.tag;',SOURCE)
        self.assertIn('c.enabled = r.collider.enabled;',SOURCE)
        self.assertIn('c.isTrigger = r.collider.isTrigger;',SOURCE)

    def test_cleanup_of_private_objects_not_native(self):
        self.assertIn('c.gameObject.name.StartsWith(RingColliderObjectPrefix, StringComparison.Ordinal)',SOURCE)
        self.assertIn('UnityEngine.Object.Destroy(c.gameObject);\n            else UnityEngine.Object.Destroy(c);',SOURCE)
        self.assertEqual(SOURCE.count('DestroyRingColliderObject(c);'),2)

    def test_debug_checks_live_bounds_after_sync(self):
        self.assertIn('Physics.SyncTransforms();\n                LogRingColliderBounds();',SOURCE)
        self.assertIn('Collider[] stock = HighLogic.LoadedSceneIsEditor ? part.GetPartColliders() : null;',SOURCE)
        self.assertIn('"; stockListed="',SOURCE)
        self.assertIn('"; physicsBounds=" + c.bounds',SOURCE)
        self.assertIn('"; partMax=" + hi.ToString("F5")',SOURCE)
        self.assertIn('if (!ScaleDebug.Enabled || !meshes.Exists(r => r.ringColliders.Count != 0)) return;',SOURCE)

    def test_hull_final_limit_not_intermediate(self):
        self.assertIn('if (faces.Count > FaceLimit * 4) return false;\n            }\n            if (faces.Count > FaceLimit) return false;',SOURCE)
        self.assertIn('FaceLimit = 252',SOURCE)
