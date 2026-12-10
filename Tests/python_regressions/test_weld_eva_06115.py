"""Source contracts for EVA interaction export (KSP runtime testing is manual)."""
import unittest
from pathlib import Path
SRC=(Path(__file__).resolve().parents[2]/'PartSculptor/MorphedPartExporter.cs').read_text()
W=SRC.split('internal sealed class StaticMuWriter',1)[1]
P=W.split('void PrepareExportColliders(Transform model)',1)[1].split('void WriteLegacyTransforms',1)[0]
O=W.split('void WriteObject(BinaryWriter w, Transform t)',1)[1].split('void WriteBakedSkin',1)[0]
E=P.split('string evaTag =',1)[1].split('bool auxiliary =',1)[0]
class WeldEva(unittest.TestCase):
    def test_canonical_tags_and_part_trigger_layer(self):
        for x in ('return "Airlock";', 'return "Ladder";', 'const int EvaTriggerLayer = 21;', 'EvaTag(live.gameObject.tag) ??', 'EvaTag(original.gameObject.tag)'):
            self.assertIn(x,W)
        self.assertIn('TransformRecord(w, exportName, t.localPosition, t.localRotation, t.localScale, exportTag, exportLayer);',O)
        self.assertIn('int exportLayer = eva ? EvaTriggerLayer : 0;',O)
    def test_eva_trigger_never_body(self):
        self.assertIn('exportColliders.Add(c, true);',E)
        self.assertIn('weldEvaTags[c.transform] = evaTag;',E)
        self.assertNotIn('hasSolid = true',E)
        self.assertIn('continue;',E)
        self.assertIn('if (!trigger) ++solidCount;',O)
    def test_disabled_recovery_requires_trigger_evidence(self):
        self.assertIn('!CanRecoverEva(c, original)',E)
        self.assertIn('original != null && original.enabled && original.isTrigger',W)
        self.assertIn('if (!SupportedCollider(c))',E)
        self.assertNotIn('c.enabled =',E)
        self.assertNotIn('c.isTrigger =',E)
    def test_active_only_and_static_scope(self):
        self.assertLess(P.index('!c.gameObject.activeInHierarchy'),P.index('string evaTag ='))
        self.assertIn('bakeSkinnedMeshes ? WeldEvaTag(c, original) : null',P)
        self.assertIn('if (removeIVA)',E)
        self.assertIn('bakeSkinnedMeshes && EvaTag(t.tag) != null ? "Untagged"',O)
        self.assertIn('weldEvaTags.Clear()',P)
    def test_child_records_and_logging(self):
        self.assertIn('Vector3.one, exportTag, exportLayer);',O)
        self.assertIn('eva ? "Untagged" : exportTag, 0',O)
        self.assertIn('[weld-eva]',E)
        self.assertIn('liveEnabled=',E)
        marker=(Path(__file__).resolve().parents[2]/'PartSculptor/PartSculptor.cs').read_text(encoding='utf-8-sig')
        self.assertIn('root.GetComponentsInChildren<Collider>(true)',marker)
        self.assertIn('"; taggedColliders=" + evaCount',marker)
if __name__=='__main__': unittest.main()
