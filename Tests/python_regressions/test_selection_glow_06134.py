import unittest
from pathlib import Path
SRC = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
class SelectionGlow(unittest.TestCase):
    def test_overlay_filtered_before_material_registration(self):
        body = SRC.split('void WriteVisualMesh(',1)[1].split('Material SnapshotWeldMaterial(',1)[0]
        self.assertIn('string.Equals(m.shader.name, "ConformalDecals/SelectionGlow", StringComparison.Ordinal)', body)
        self.assertIn('if (retainedSlots.Count == 0) return;', body)
        self.assertLess(body.index('if (retainedSlots.Count == 0) return;'),body.index('w.Write(Filter)'))
        self.assertIn('WriteMesh(w, mesh, true, retainedSlots)',body)
        self.assertIn('foreach (int slot in retainedSlots)',body)
        self.assertIn('w.Write(retainedSlots.Count)',body)
        self.assertIn('if (slot >= mesh.subMeshCount)',body)
        self.assertIn('if (slots.Length < mesh.subMeshCount)',body)
    def test_mesh_submesh_mapping(self):
        self.assertIn('int submeshCount = retainedSlots == null ? m.subMeshCount : retainedSlots.Count;', SRC)
        self.assertIn('int i = retainedSlots == null ? exportedSlot : retainedSlots[exportedSlot];', SRC)
        self.assertIn('int[] indices = m.GetTriangles(i);', SRC)
