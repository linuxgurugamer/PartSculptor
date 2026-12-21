"""Source integration contracts; KSP/Unity runtime tests are separate."""
import unittest
from pathlib import Path
from weld_sources import EXPORT_SOURCE, ROOT
SRC = EXPORT_SOURCE
class WeldVariantsEffects(unittest.TestCase):
    def test_source_wrapper_and_live_geometry(self):
        self.assertIn('"welded_part_" + source.Part.partInfo.name + "_" + index.ToString(CultureInfo.InvariantCulture)', SRC)
        self.assertIn('TransformRecord(w, source.Wrapper.OutputName', SRC)
        self.assertIn('child.gameObject.activeInHierarchy && child.GetComponentInParent<Part>() == part', SRC)
        self.assertIn('renderer != null && renderer.enabled', SRC)
    def test_visual_switches_baked_in_all_retention_paths(self):
        self.assertIn('else if (Exporter.IsWeldVisualSwitcher(module))', (ROOT / 'Welding/WeldPlanValidator.cs').read_text())
        for text in ('IsBakedWeldModule(p, config)', 'IsBakedWeldModule(source.Part, module)', 'subtype.HasValue("transform")', 'n.name == "TEXTURE"'):
            self.assertIn(text, SRC)
    def test_current_texture_overrides_and_no_live_material_mutation(self):
        for text in ('renderer.GetPropertyBlock(block, slot)', 'renderer.GetPropertyBlock(block)', 'block.GetTexture(property)', 'new Material(original)', 'snapshot.SetTexture(property, texture)', 'snapshot.SetTextureScale(property', 'UnityEngine.Object.Destroy(snapshot)'):
            self.assertIn(text, SRC)
    def test_effects_plan_and_copy(self):
        for text in ('PlanWeldEffects(result, removeFunctionality)', 'foreach (ConfigNode stanza in plan.EffectStanzas.nodes) cfg.AddNode(Copy(stanza));', 'target = cfg.AddNode(original.name)', 'WeldEffectStanzas(source.Config).SelectMany(WeldEffectTransforms)', 'RemapWeldEffectReferences(copy, source.EffectNames)', 'RemapWeldTransformReferences(copy, source.EffectTransformNames ?? source.TransformNames)', 'source.EffectNames.TryGetValue(effect.name', 'if (signatures.Add(signature +'):
            self.assertIn(text, SRC)
        self.assertIn('n.name == "EFFECTS" || n.name.StartsWith("EFFECTS:"', SRC)
        self.assertIn('Concat(WeldEffectStanzas(source.Config).Select(WeldSignature))', SRC)
    def test_one_definition_all_emitter_locations(self):
        plan = SRC.split('static void PlanSharedEffectTransforms(', 1)[1].split('static void RemapWeldEffectReferences(', 1)[0]
        self.assertRegex(plan, r'group.Skip\(1\)\)\s*\{\s*duplicate.UsesSharedEffects = true;\s*duplicate.SharedEffectOwner = group.First\(\);')
        self.assertIn('if (source.UsesSharedEffects && source.RcsRunningEffects.Count == 0) continue;', SRC)
        self.assertIn('foreach (WeldSource source in group)', plan)
        self.assertIn('source.EffectTransformNames[target] = alias', plan)
        self.assertIn('nozzle.GetComponentInParent<Part>() == source.Part', plan)
        self.assertIn('Name = alias, Parent = nozzle', plan)
        self.assertIn('Position = Vector3.zero, Rotation = Quaternion.identity, Scale = Vector3.one', plan)
        self.assertNotIn('source.TransformNames[target] =', plan)
if __name__ == '__main__': unittest.main()
