"""Source integration contracts; KSP/Unity runtime tests are separate."""
import unittest
from pathlib import Path
SRC = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
class WeldVariantsEffects(unittest.TestCase):
    def test_source_wrapper_and_live_geometry(self):
        self.assertIn('"welded_part_" + source.Part.partInfo.name + "_" + index.ToString(CultureInfo.InvariantCulture)', SRC)
        self.assertIn('TransformRecord(w, MorphedPartExporter.WeldWrapperName(source, i)', SRC)
        self.assertIn('child.gameObject.activeInHierarchy && child.GetComponentInParent<Part>() == part', SRC)
        self.assertIn('renderer != null && renderer.enabled', SRC)
    def test_visual_switches_baked_in_all_retention_paths(self):
        for text in ('IsBakedWeldModule(p, config)', 'IsBakedWeldModule(source.Part, module)', 'WeldConfigModules(editedPart).Any(IsWeldVisualSwitcher)', 'subtype.HasValue("transform")', 'n.name == "TEXTURE"'):
            self.assertIn(text, SRC)
    def test_current_texture_overrides_and_no_live_material_mutation(self):
        for text in ('renderer.GetPropertyBlock(block, slot)', 'renderer.GetPropertyBlock(block)', 'block.GetTexture(property)', 'new Material(original)', 'snapshot.SetTexture(property, texture)', 'snapshot.SetTextureScale(property', 'UnityEngine.Object.Destroy(snapshot)'):
            self.assertIn(text, SRC)
    def test_effects_plan_and_copy(self):
        for text in ('PlanWeldEffects(result, removeFunctionality)', 'if (!removeFunctionality) CopyWeldEffects(cfg, sources);', 'target = cfg.AddNode(original.name)', 'WeldEffectStanzas(source.Config).SelectMany(WeldEffectTransforms)', 'RemapWeldEffectReferences(copy, source.EffectNames)', 'RemapWeldTransformReferences(copy, source.TransformNames)', 'source.EffectNames.TryGetValue(effect.name', 'if (signatures.Add(signature +'):
            self.assertIn(text, SRC)
        self.assertIn('n.name == "EFFECTS" || n.name.StartsWith("EFFECTS:"', SRC)
        self.assertIn('Concat(WeldEffectStanzas(source.Config).Select(WeldSignature))', SRC)
if __name__ == '__main__': unittest.main()
