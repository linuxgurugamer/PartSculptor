"""Source contracts for linked-mesh-only fuel ducts; KSP integration is not simulated."""
import unittest
from pathlib import Path
from weld_sources import EXPORT_SOURCE
from weld_sources import ROOT
S = EXPORT_SOURCE + (ROOT / 'Welding/WeldPlanBuilder.cs').read_text()
M = S.split('internal static bool IsWeldCompoundModule(string name)', 1)[1].split('internal static bool HasWeldCompound(', 1)[0]
C = (ROOT / 'Welding/WeldRules.cs').read_text()

class LinkedMeshCompound(unittest.TestCase):
    def test_linked_mesh_independently_matches(self):
        self.assertIn('WeldRules.Find(name?.Trim())?.Handler == "Compound"', M)
        self.assertIn('module = CModuleLinkedMesh\n        action = VisualOnly\n        handler = Compound', (ROOT.parent/'GameData/PartSculptor/Rules.cfg').read_text())
    def test_live_prefab_and_patched_config(self):
        for token in ('match = rule?.Handler == "Compound" ? rule : null', 'MatchPart(part, compoundRules)', 'new[] { part, info.partPrefab }', 'MatchModule(candidates, name)'):
            self.assertIn(token, C)
    def test_shared_options_and_label(self):
        for token in ('WeldedPartExporter.HasWeldCompound(p) ? " [Compound part]"', 'compoundLabel + blockedLabel', 'draft.Selection.Compounds.Count != 0', 'if (session.IncludeCompoundParts == false)', 'source.CompoundVisualOnly = HasWeldCompound(p);', '[weld-compound]', 'source.Config.RemoveNode(module)', 'if (source.CompoundVisualOnly) ValidateGeometry(beforeRender, beforeSolid, true)'):
            self.assertIn(token, S)
if __name__ == '__main__': unittest.main()
