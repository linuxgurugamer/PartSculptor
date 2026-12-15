"""Source-level contracts for trigger-only sources; Unity runtime testing is manual."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
W = S.split('internal void SaveWelded(', 1)[1].split('void ValidateGeometry(', 1)[0]
H = S.split('bool HasAuthoredTriggerOnlyGeometry(Transform model)', 1)[1].split('void ValidateGeometry(', 1)[0]
V = S.split('void ValidateGeometry(', 1)[1].split('static Collider FindPrefabCollider', 1)[0]
class TriggerOnlyWeld(unittest.TestCase):
    def test_positive_prefab_evidence(self):
        for check in ('FindPrefabCollider(part, c)', '!c.isTrigger || original == null || !original.isTrigger', '!c.enabled || !original.enabled || !SupportedCollider(c)', 'return hasAuthoredTrigger;', 'FaceMorphSupport.IsConventionalExportBody(mc)', 'morph.IsExportBodyCollider(mc)'):
            self.assertIn(check, H)
        self.assertIn('exportColliders.TryGetValue(c, out exportedTrigger) && exportedTrigger', H)
        self.assertIn('c.GetComponentInParent<Part>() != part', H)
        self.assertNotIn('c.isTrigger =', H)
    def test_weld_only_exception_and_global_validation(self):
        self.assertIn('else if (solidCount == beforeSolid && HasAuthoredTriggerOnlyGeometry(source.Model))', W)
        self.assertIn('ValidateGeometry(beforeRender, beforeSolid, true);', W)
        self.assertIn('else ValidateGeometry(beforeRender, beforeSolid);', W)
        self.assertIn('if (solidCount == 0) throw', W)
        self.assertIn('ValidateGeometry(0, 0);', S)
        self.assertIn('if (renderCount == beforeRender)', V)
        self.assertIn('if (!visualOnly && solidCount == beforeSolid)', V)
    def test_static_snapshot_and_logging(self):
        self.assertIn('if (removeIVA || (exportColliders.TryGetValue(c, out exportedTrigger) && exportedTrigger))', H)
        self.assertIn('Log.Warning("[weld-collider]', W)
        self.assertIn('if (renderCount == beforeRender || (!visualOnly && solidCount == beforeSolid))', V)
