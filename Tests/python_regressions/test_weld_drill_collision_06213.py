"""Source contracts for drill collision policy; terrain behavior requires Unity/KSP."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
P = S.split('void PrepareExportColliders(Transform model)', 1)[1].split('void WriteLegacyTransforms', 1)[0]
D = P.split('if (IsMovingWeldDrillCollider(c))', 1)[1].split('bool auxiliary', 1)[0]
class DrillCollision(unittest.TestCase):
    def test_only_impact_drill_group_motion(self):
        self.assertIn('MorphedPartExporter.IsWeldAnimationGroup(group.Module) && MorphedPartExporter.HasWeldDrillImpact(group.Source)', S)
        self.assertIn('!string.IsNullOrEmpty(m.GetValue("ImpactTransform"))', S)
        self.assertIn('if (sampleDrill && node.Source != binding.Source.Model)', S)
        self.assertIn('binding.Source.DrillAnimatedWeldTransforms.Add(node.Source)', S)
        self.assertIn('bakeSkinnedMeshes && !removeIVA && currentWeldSource != null', S)
        self.assertIn('t == c.transform || c.transform.IsChildOf(t)', S.split('bool IsMovingWeldDrillCollider',1)[1].split('void PrepareExportColliders',1)[0])
    def test_moving_drill_never_promoted_to_solid(self):
        self.assertIn('if (!c.enabled)', D)
        self.assertIn('skipped disabled moving drill collider', D)
        self.assertIn('exportColliders.Add(c, true)', D)
        self.assertNotIn('exportColliders.Add(c, false)', D)
        self.assertNotIn('c.isTrigger =', D)
        self.assertIn('!SupportedCollider(c)', D)
        self.assertIn('IsMovingWeldDrillCollider(c)) continue;', S)
    def test_stationary_and_whole_weld_safeguards(self):
        self.assertIn('bool trigger = auxiliary || (c.isTrigger && !prefabSolid && !knownBody);', P)
        self.assertIn('if (solidCount == 0) throw', S)
        self.assertIn('else ValidateGeometry(beforeRender, beforeSolid);', S)
