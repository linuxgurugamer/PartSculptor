"""Static integration checks; actual legacy particle assets/orientation require KSP."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
SRC = (ROOT / 'PartSculptor/MorphedPartExporter.cs').read_text()
FX = (ROOT / 'PartSculptor/LegacyEngineFXConverter.cs').read_text()
PLAN = SRC.split('static void PlanLegacyWeldEffects(', 1)[1].split('static List<WeldSource> PrepareWeld(', 1)[0]
COPY = SRC.split('static ConfigNode CopyWeldEngineModule(', 1)[1].split('static void PlanLegacyWeldEffects(', 1)[0]
class LegacyEngineFX0690(unittest.TestCase):
    def test_conversion_is_config_only_and_preserves_consolidation(self):
        self.assertIn('PlanLegacyWeldEffects(result, removeFunctionality);', SRC)
        self.assertLess(SRC.index('PlanDuplicateEngineModules(result, removeFunctionality);'), SRC.index('PlanLegacyWeldEffects(result, removeFunctionality);'))
        self.assertIn('copy.SetValue("name", "ModuleEnginesFX", true)', COPY)
        self.assertLess(COPY.index('copy.SetValue("name"'), COPY.index('copies <= 1'))
        self.assertIn('source.EngineHeatTotals.TryGetValue(module, out heat)', COPY)
        self.assertIn('Number(thrust * copies)', COPY)
        self.assertIn('module.GetValue("name") == "ModuleEngines"', FX)
        self.assertNotIn('module.SetValue(', FX)
        self.assertIn('Compile Include="LegacyEngineFXConverter.cs"', (ROOT/'PartSculptor/PartSculptor.csproj').read_text())
    def test_legacy_effect_groups_and_validation(self):
        for token in ('"powerEffectName"','"engageEffectName"','"disengageEffectName"','"flameoutEffectName"','"AUDIO"','"PREFAB_PARTICLE"','"clip"','"prefabName"','"transformName"','"oneShot"','CultureInfo.InvariantCulture','fields.Length != 7','float.IsNaN','float.IsInfinity'):
            self.assertIn(token, FX)
        self.assertIn('source.ConvertedLegacyValues.Add(value)', PLAN)
        self.assertIn('source.ConvertedLegacyValues.Contains(field)', SRC)
        self.assertIn('!source.ConvertedLegacyValues.Contains(v)', SRC)
    def test_particle_transforms_are_unique_and_follow_source_frame(self):
        for token in ('UniqueLegacyName(usedTransforms, "engine_"','source.LegacyTransforms.Add','root.TransformPoint(position)','parent.InverseTransformPoint(worldPosition)','Quaternion.Inverse(parent.rotation) * worldRotation','t.gameObject.activeInHierarchy','ReferenceEquals(effect.Parent, parent)','WriteLegacyTransforms(w, null);','WriteLegacyTransforms(w, t);'):
            self.assertIn(token, SRC)
        self.assertIn('Quaternion.LookRotation(direction, up)', PLAN)
        self.assertIn('source.TransformNames.Values', PLAN)
    def test_shared_group_with_distinct_emitters(self):
        self.assertIn('source.EngineIdentity + "\\n" + definition.Field', PLAN)
        self.assertIn('source.EffectNames.TryGetValue(group, out mapped)', PLAN)
        self.assertIn('source.LegacyEngineEffectFields[module][definition.Field] = group', PLAN)
        self.assertIn('added.Add(entry.Group + "\\n" + WeldSignature(entry.Node))', PLAN)
        self.assertIn('group.AddNode(Copy(entry.Node))', PLAN)
    def test_static_and_modern_engines(self):
        self.assertIn('if (modules.Length == 0) continue;', PLAN)
        self.assertLess(PLAN.index('if (removeFunctionality)'), PLAN.index('source.LegacyTransforms.Add'))
        self.assertIn('if (!removeFunctionality) CopyWeldEffects(cfg, sources);', SRC)
        self.assertIn('if (!removeFunctionality) CopyLegacyWeldEffects(cfg, sources);', SRC)
        self.assertIn('source.Config.values', PLAN)
        self.assertIn('WeldConfigModules(source.Config).Where(LegacyEngineFXConverter.IsLegacyEngine)', PLAN)
if __name__ == '__main__': unittest.main()
