"""Source contracts for live-only welding; supersedes 0.0.6.84 variant inference."""
import unittest
from pathlib import Path
SRC=(Path(__file__).resolve().parents[2]/'PartSculptor/MorphedPartExporter.cs').read_text()
WRITER=SRC.split('internal sealed class StaticMuWriter',1)[1]
OBJECT=WRITER.split('void WriteObject(BinaryWriter w, Transform t)',1)[1].split('void WriteBakedSkin',1)[0]
class ActiveObjects(unittest.TestCase):
    def test_no_variant_visibility_or_material_inference(self):
        for code in ('WeldVariantSnapshot', 'weldVariant.IsActive', 'selected.InfoGameObjects', 'weldVariant.StockMaterial', 'CopySourceMaterial(selected)'):
            self.assertNotIn(code,SRC)
    def test_only_live_active_owned_hierarchy(self):
        for code in ('!t.gameObject.activeInHierarchy || t.GetComponentInParent<Part>() != part', 'child.gameObject.activeInHierarchy && child.GetComponentInParent<Part>() == part', 'renderer != null && renderer.enabled && renderer.gameObject.activeInHierarchy', '!skin.enabled || !skin.gameObject.activeInHierarchy'):
            self.assertIn(code,OBJECT)
        self.assertNotIn('activeSelf',OBJECT)
        self.assertIn('source.Model.GetComponentsInChildren<Transform>(false)',SRC)
        self.assertIn('model.GetComponentsInChildren<Collider>(false)',WRITER)
        self.assertIn('!c.gameObject.activeInHierarchy',WRITER)
        self.assertIn('!renderer.gameObject.activeInHierarchy || !renderer.enabled',WRITER)
    def test_live_materials_and_source_isolation(self):
        for code in ('renderer.sharedMaterials', 'renderer.GetPropertyBlock(block, slot)', 'CopySourceMaterial(original)', 'sourceMaterialCopies.Clear()', 'new Material(original)', 'UnityEngine.Object.Destroy(snapshot)'):
            self.assertIn(code,WRITER)
    def test_log_actual_exported_mesh(self):
        for code in ('[weld-variant]', 'exporting live active GameObjects only', 'exportedMesh=', 'mesh.vertexCount', 'mainTexture='):
            self.assertIn(code,WRITER)
if __name__=='__main__': unittest.main()
