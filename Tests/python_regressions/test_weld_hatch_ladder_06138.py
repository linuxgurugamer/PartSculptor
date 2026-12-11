"""Source contracts; verify actual EVA grab/board in KSP."""
import unittest
from pathlib import Path
R=Path(__file__).resolve().parents[2]
S=(R/'PartSculptor/MorphedPartExporter.cs').read_text()
M=(R/'PartSculptor/PartSculptor.cs').read_text(encoding='utf-8-sig')
class HatchLadder(unittest.TestCase):
    def test_recovery_is_scoped_to_hatch_owner_and_authored_trigger(self):
        h=S.split('bool CanRecoverInactiveHatchLadder(',1)[1].split('void PrepareDetachedEvaColliders',1)[0]
        for x in ('OwnedEvaCollider(part, retainedWeldHatch.transform)', 'original.isTrigger', 'EvaTag(original.gameObject.tag) != "Ladder"', 'FaceMorphSupport.PrefabTransform(part, t)', '!prefab.gameObject.activeSelf', 't != c.transform'):
            self.assertIn(x,h)
        self.assertIn('!active && tag == "Ladder" && CanRecoverInactiveHatchLadder(c, original)',S)
        self.assertIn('!active && !primaryRecovery && !ladderRecovery',S)
        self.assertIn('else if (weldEvaTags[c.transform] == "Ladder") ++writtenWeldLadders;',S)
    def test_runtime_layer_restore_is_owned_active_trigger_only(self):
        h=M.split('private void CheckWeldLadders(',1)[1].split('private void CheckWeldAirlock(',1)[0]
        for x in ('!c.isTrigger', 'c.gameObject.tag != "Ladder"', 'owner != part', 'c.enabled && c.gameObject.activeInHierarchy', 'c.gameObject.layer = 21', 'validLadders='):
            self.assertIn(x,h)
        self.assertNotIn('SetActive(',h)
        self.assertIn('CheckWeldLadders("flight ready");',M)
if __name__=='__main__': unittest.main()
