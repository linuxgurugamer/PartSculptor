"""Source contracts for solid colliders under auxiliary-looking names."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
P = S.split('void PrepareExportColliders(Transform model)', 1)[1].split('void WriteLegacyTransforms', 1)[0]

class AirlockSolidCollider(unittest.TestCase):
    def test_prefab_evidence_overrides_name_heuristic(self):
        self.assertIn('bool prefabSolid = original != null && original.enabled && !original.isTrigger;', P)
        self.assertIn('bool auxiliary = auxiliaryByNameOrTag && (!prefabSolid || WeldEvaTag(c, original) != null);', P)
        self.assertIn('bool trigger = auxiliary || (c.isTrigger && !prefabSolid && !knownBody);', P)
        self.assertLess(P.index('original = FindPrefabCollider(part, nativePrimitive)'), P.index('bool prefabSolid'))
        self.assertIn('solid prefab overrides auxiliary name heuristic', P)

    def test_explicit_eva_and_drill_policy_take_priority(self):
        self.assertLess(P.index('if (evaTag != null)'), P.index('bool auxiliary ='))
        self.assertLess(P.index('if (IsMovingWeldDrillCollider(c))'), P.index('bool auxiliary ='))
        self.assertLess(P.index('IsSurfaceAttachHelper(c.transform)'), P.index('bool auxiliary ='))
        self.assertIn('exportColliders.Add(c, true)', P)

    def test_body_recovery_and_validation_preserved(self):
        self.assertIn('if (prefabSolid && SupportedCollider(c)) recovery.Add(c);', P)
        self.assertIn('if (!hasSolid) exportColliders.Add(c, false);', P)
        self.assertIn('if (solidCount == 0) throw', S)
        self.assertIn('Selected part has no exportable solid collider:', S)
        self.assertNotIn('c.isTrigger =', P)
        self.assertNotIn('c.enabled =', P)
