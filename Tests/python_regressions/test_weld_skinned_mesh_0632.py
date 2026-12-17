"""Source contracts for weld-only skin baking. Unity execution requires KSP."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE
SRC = EXPORT_SOURCE
SAVE = SRC.split('internal void Save(Transform model',1)[1].split('internal void SaveWelded',1)[0]
WELD = SRC.split('internal void SaveWelded',1)[1].split('static void F(',1)[0]
OBJECT = SRC.split('void WriteObject(BinaryWriter w, Transform t)',1)[1].split('void WriteBakedSkin',1)[0]
BAKE = SRC.split('void WriteBakedSkin(BinaryWriter w, SkinnedMeshRenderer skin)',1)[1].split('void WriteVisualMesh',1)[0]
VISUAL = SRC.split('void WriteVisualMesh(BinaryWriter w, Renderer renderer, Mesh mesh)',1)[1].split('static void WriteCollider',1)[0]

class WeldSkinnedMesh(unittest.TestCase):
    def test_weld_only(self):
        self.assertIn('bakeSkinnedMeshes = true;', WELD)
        self.assertIn('bakeSkinnedMeshes = false;', SAVE)
        self.assertIn('if (!bakeSkinnedMeshes && t.GetComponent<SkinnedMeshRenderer>() != null)', OBJECT)
        self.assertIn('if (bakeSkinnedMeshes)', OBJECT)

    def test_bake_current_pose_and_cleanup(self):
        self.assertIn('var bakedMesh = new Mesh();', BAKE)
        self.assertIn('skin.BakeMesh(bakedMesh);', BAKE)
        self.assertIn('WriteVisualMesh(w, skin, bakedMesh);', BAKE)
        self.assertIn('finally { UnityEngine.Object.Destroy(bakedMesh); }', BAKE)
        self.assertNotIn('skin.sharedMesh =', BAKE.replace('skin.sharedMesh ==', ''))
        self.assertNotIn('skin.enabled =', BAKE)

    def test_visible_owned_meshes(self):
        self.assertIn('foreach (SkinnedMeshRenderer skin in t.GetComponents<SkinnedMeshRenderer>())', OBJECT)
        self.assertIn('if (!skin.enabled || !skin.gameObject.activeInHierarchy) continue;', OBJECT)
        self.assertIn('child.gameObject.activeInHierarchy && child.GetComponentInParent<Part>() == part', OBJECT)

    def test_transform_and_renderer_coexistence(self):
        self.assertIn('t.localPosition, t.localRotation, t.localScale', OBJECT)
        self.assertIn('WriteVisualMesh(w, renderer, filter.sharedMesh);', OBJECT)
        self.assertIn('if (hasVisual)', OBJECT)
        self.assertIn('Vector3.zero, Quaternion.identity, Vector3.one, eva ? "Untagged" : exportTag, 0', OBJECT)
        self.assertIn('if (hasVisual) w.Write(EndChild);', OBJECT)

    def test_static_materials_and_geometry(self):
        self.assertIn('w.Write(Filter); WriteMesh(w, mesh, true);', VISUAL)
        self.assertIn('renderer.sharedMaterials', VISUAL)
        self.assertIn('slots.Length != mesh.subMeshCount', VISUAL)
        self.assertIn('renderer.shadowCastingMode', VISUAL)
        self.assertIn('renderer.receiveShadows', VISUAL)
        self.assertIn('++renderCount;', VISUAL)

    def test_collision_validation_and_no_preview_baking(self):
        self.assertIn('ValidateGeometry(beforeRender, beforeSolid);', WELD)
        self.assertIn('if (!trigger) ++solidCount;', OBJECT)
        self.assertNotIn('solidCount', BAKE)
        self.assertEqual(SRC.count('skin.BakeMesh(bakedMesh);'), 1)
        self.assertNotIn('BakeMesh(', SRC.split('internal sealed partial class StaticMuWriter',1)[0])
