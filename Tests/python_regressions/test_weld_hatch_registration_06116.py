"""Source checks; Unity/KSP runtime verification is still required."""
import unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
W=(ROOT/'PartSculptor/MorphedPartExporter.cs').read_text().split('internal sealed class StaticMuWriter',1)[1]
M=(ROOT/'PartSculptor/PartSculptor.cs').read_text(encoding='utf-8-sig').split('public partial class ModulePartSculptor',1)[0]
D=W.split('void PrepareDetachedEvaColliders(Transform model)',1)[1].split('void WriteDetachedEvaColliders',1)[0]
S=W.split('void WriteDetachedEvaColliders(BinaryWriter w)',1)[1].split('void PrepareExportColliders',1)[0]
class HatchRegistration(unittest.TestCase):
    def test_stock_primary_hatch_used(self):
        self.assertIn('if (owner.airlock == live.transform) return "Airlock";',W)
        self.assertIn('EvaTag(live.gameObject.tag) != null && live.isTrigger',W)
    def test_separate_scan_and_ownership(self):
        for x in ('part.GetComponentsInChildren<Collider>(true)', 'OwnedEvaCollider(part, c.transform)', 'exportColliders.ContainsKey(c)', 'OrderByDescending(c => c.gameObject.activeInHierarchy)', 'part.airlock == c.transform && !hasActiveHatch', 'if ((!active && !primaryRecovery && !ladderRecovery) || (insideModel && active)) continue;'):
            self.assertIn(x,D)
    def test_detached_only_collider_and_transform_chain(self):
        for x in ('t.localPosition, t.localRotation, t.localScale','i == 0 ? EvaTriggerLayer : 0','WriteCollider(w, c, true);','i <= chain.Count'):
            self.assertIn(x,S)
        self.assertNotIn('WriteObject(',S)
        self.assertNotIn('WriteVisualMesh',S)
        self.assertIn('WriteDetachedEvaColliders(w);',W)
        self.assertIn('PrepareDetachedEvaColliders(model);',W)
    def test_scope_and_static(self):
        self.assertIn('if (!bakeSkinnedMeshes || removeIVA) return;',D)
        self.assertIn('detachedEvaColliders.Clear();',W)
        self.assertNotIn('SetActive(',D+S)
    def test_runtime_reference_check(self):
        for x in ('part.CrewCapacity <= 0','!c.enabled || !c.isTrigger || !c.gameObject.activeInHierarchy','nearest == owner','if (!valid && candidate != null)','part.airlock = candidate;','CheckWeldAirlock("OnStartFinished");','CheckWeldAirlock("flight ready");'):
            self.assertIn(x,M)
    def test_diagnostics(self):
        for x in ('stockAirlock=', 'exportedHatches=', 'detachedTriggers='):
            self.assertIn(x,D)
        for x in ('registeredAirlock=', 'validTriggers=', 'validStockReference='):
            self.assertIn(x,M)
if __name__=='__main__': unittest.main()
