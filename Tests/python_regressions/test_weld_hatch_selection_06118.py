"""Source integration checks; the actual MU round trip requires Unity/KSP."""
from pathlib import Path
import unittest

S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()

def section(a, b):
    return S.split(a, 1)[1].split(b, 1)[0]

class WeldHatchSelection(unittest.TestCase):
    def test_discovery_uses_owned_live_and_prefab_hatches(self):
        d = section('internal static List<Collider> GetWeldHatches(', 'internal static string WeldHatchLabel(')
        for token in ('owner.GetComponentsInChildren<Collider>(true)', 'OwnedEvaCollider(owner, c.transform)', 'FindPrefabCollider(owner, c)', 'WeldEvaTag(owner, c, original) != "Airlock"', 'CanRecoverEva(owner, c, original)', 'seen.TryGetValue(c.transform, out index)', 'owner.airlock == c.transform', 'if (active.Count != 0) result.AddRange(active)', 'else if (primary != null) result.Add(primary)'):
            self.assertIn(token, d)
    def test_choice_labels_and_single_hatch(self):
        u = section('static bool DrawWeldHatches(', 'static string WeldConfigBasis(')
        self.assertIn('RemoveWeldIVAAndCrew || weldHatches.Count == 0', u)
        self.assertIn('weldHatches.Count == 1', u)
        self.assertIn('if (referenceWeldHatch != null)', u)
        self.assertIn('selectedWeldHatch = hatch;', u)
        self.assertIn('weldRevision', u)
        self.assertIn('!hatchError && titleError == null', S)
        self.assertIn('vesselRows.IndexOf(owner) + 1', S)
        self.assertIn('ColliderPath(hatch.transform)', S)
    def test_changes_reset_choice_and_revalidate(self):
        d = section('static void RefreshWeldHatches()', 'static bool DrawWeldHatches(')
        for token in ('!weldHatches.SequenceEqual(live)', 'selectedWeldHatch = referenceWeldHatch != null ? referenceWeldHatch :', '++weldRevision;', 'confirmWeldWarning = false;'):
            self.assertIn(token, d)
        self.assertIn('RefreshWeldHatches();\n                if (revision != weldRevision)', S)
        r = section('internal static Collider ResolveWeldHatch(', 'void PrepareDetachedEvaColliders(')
        for token in ('if (staticOnly) return null;', '!hatches.Contains(selected)', 'preferred == null && hatches.Count > 1 && selected == null', 'selected != null ? selected : hatches.FirstOrDefault()', '!CanExportWeldHatch(retained)'):
            self.assertIn(token, r)
        self.assertEqual(S.count('StaticMuWriter.ResolveWeldHatch(anchor, parts, removeFunctionality && !keepIVAAndCrew, selectedHatch)'), 2)
    def test_writer_filters_both_hatch_paths(self):
        d = section('void PrepareDetachedEvaColliders(', 'void WriteDetachedEvaColliders(')
        e = section('void PrepareExportColliders(', 'void WriteLegacyTransforms(')
        self.assertIn('if (tag == "Airlock" && c != retainedWeldHatch) continue;', d)
        self.assertIn('if (evaTag == "Airlock" && c != retainedWeldHatch)', e)
        self.assertIn('exportColliders.Add(c, true);', e)
        self.assertNotIn('tag == "Ladder" && c != retainedWeldHatch', d+e)
    def test_tags_and_geometry(self):
        o = section('void WriteObject(', 'void WriteBakedSkin(')
        self.assertIn('bakeSkinnedMeshes && EvaTag(t.tag) != null ? "Untagged"', o)
        self.assertIn('WriteVisualMesh(w, renderer, filter.sharedMesh)', o)
        self.assertIn('if (eva && evaTag == "Airlock")', o)
        self.assertIn('Vector3.one, "Untagged", 0)', o)
        self.assertNotIn('SetActive(', o)
    def test_exact_count_checked_before_finishing_mu(self):
        w = section('internal void SaveWelded(', 'static void F(')
        self.assertIn('retainedWeldHatch = retainedHatch;', w)
        self.assertIn('int expectedHatches = retainedWeldHatch == null ? 0 : 1;', w)
        self.assertLess(w.index('if (writtenWeldHatches != expectedHatches)'), w.index('w.Write(Materials)'))
        self.assertIn('if (weldEvaTags[c.transform] == "Airlock") ++writtenWeldHatches;', S)
        self.assertIn('if (bakeSkinnedMeshes && c == retainedWeldHatch) ++writtenWeldHatches;', S)

if __name__ == '__main__': unittest.main()
