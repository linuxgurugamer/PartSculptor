"""Source contracts for linked-mesh-only fuel ducts; KSP integration is not simulated."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
M = S.split('internal static bool IsWeldCompoundModule(string name)', 1)[1].split('static bool IsWeldCompoundPartClass(', 1)[0]
C = S.split('static bool HasWeldCompoundController(Part p)', 1)[1].split('internal static void ValidateWeldCompoundConfig(', 1)[0]

class LinkedMeshCompound(unittest.TestCase):
    def test_linked_mesh_independently_matches(self):
        self.assertIn('name = name == null ? null : name.Trim()', M)
        self.assertIn('||\n                string.Equals(name, "CModuleLinkedMesh", StringComparison.OrdinalIgnoreCase) ||', M)
    def test_live_prefab_and_patched_config(self):
        for token in ('IsWeldCompoundModule(module.moduleName)', 'IsWeldCompoundModule(type.Name)', 'if (HasWeldCompoundController(p)) return true;', 'HasWeldCompoundController(p.partInfo.partPrefab)) return true;', 'WeldConfigModules(cfg).Any(m => m.GetValues("name").Any(IsWeldCompoundModule))'):
            self.assertIn(token, C)
    def test_shared_options_and_label(self):
        for token in ('MorphedPartExporter.HasWeldCompound(p) ? " [Compound part]"', 'compoundLabel + blockedLabel', 'weldSelection.Any(MorphedPartExporter.HasWeldCompound)', 'includeWeldCompounds != false || !MorphedPartExporter.HasWeldCompound(p)', 'source.CompoundVisualOnly = HasWeldCompound(p);', '[weld-compound]', 'source.Config.RemoveNode(module)', 'if (source.CompoundVisualOnly) ValidateGeometry(beforeRender, beforeSolid, true)'):
            self.assertIn(token, S)
if __name__ == '__main__': unittest.main()
