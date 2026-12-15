"""Source contracts for native MU skin serialization; actual playback requires KSP."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[2] / "PartSculptor/MorphedPartExporter.cs").read_text(encoding="utf-8-sig")
P = S.split("static void PlanWeldSkinnedMeshes(", 1)[1].split("static void PlanWeldAnimations(", 1)[0]
W = S.split("void WriteVisualMesh(BinaryWriter w, Renderer renderer, Mesh mesh, SkinnedMeshRenderer nativeSkin)",1)[1].split("Material SnapshotWeldMaterial",1)[0]
M = S.split("static void WriteMesh(",1)[1].split("void WriteMaterial(",1)[0]
class WeldNativeSkin(unittest.TestCase):
    def test_per_source_bone_names_and_rejections(self):
        for t in ('if (removeFunctionality) return;', 'source.OwnedAnimationGroups.Count == 0', 'owned[source].Contains(bone)', 'owned[source].Count(t => t.name == bone.name) != 1', '"weld_bone_" + index.ToString', 'while (!used.Add(mapped))', 'source.TransformNames.Add(bone.name, mapped)', 'owned.Sum(pair => pair.Value.Count', 'mesh.blendShapeCount != 0', 'source.PreservedWeldSkins.Add(skin)'):
            self.assertIn(t,P)
        self.assertIn('PlanWeldAnimations(result, removeFunctionality);\n            PlanWeldSkinnedMeshes(result, removeFunctionality);',S)
    def test_native_record_order(self):
        self.assertIn('SkinnedRendererRecord = 9, BoneWeights = 20, BindPoses = 21',S)
        tokens=['else w.Write(SkinnedRendererRecord);','w.Write(retainedSlots.Count);','w.Write(index);','V(w, bounds.center); V(w, bounds.size);','w.Write((int)nativeSkin.quality);','w.Write((byte)1);','w.Write(bones.Length);','w.Write(MorphedPartExporter.WeldExportTransformName(currentWeldSource, bone));','WriteMesh(w, mesh, true, retainedSlots, bones.Length);']
        self.assertEqual([W.index(t) for t in tokens], sorted(W.index(t) for t in tokens))
    def test_weight_and_bindpose_records(self):
        self.assertIn('w.Write(BoneWeights);', M)
        self.assertIn('w.Write(BindPoses); w.Write(poses.Length);', M)
        for i in range(4): self.assertIn(f'WriteBoneInfluence(w, weight.boneIndex{i}, weight.weight{i}, boneCount);',M)
        self.assertIn('F(w, pose[row, column]);',M)
        self.assertIn('w.Write(weight == 0f ? 0 : index);',M)
        self.assertLess(M.index('w.Write(BindPoses)'),M.index('w.Write(MeshEnd)'))
    def test_native_and_static_paths_are_distinct(self):
        self.assertIn('currentWeldSource.PreservedWeldSkins.Contains(skin)',S)
        self.assertIn('else WriteBakedSkin(w, skin);',S)
        self.assertIn('WriteVisualMesh(w, skin, skin.sharedMesh, skin);',S)
        self.assertIn('!binding.Source.PreservedWeldSkins.Contains(r)',S)
        self.assertIn('WeldAnimationPath(binding.Source, node.Source, sourceIndex)',S)
