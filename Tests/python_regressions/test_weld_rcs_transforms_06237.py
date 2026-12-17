"""Source-level checks for RCS transform isolation (runtime MU/KSP checks are manual)."""
import unittest
from pathlib import Path

S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
PLAN = S.split('static void PlanWeldRcsTransforms(', 1)[1].split('static void ValidateWeldRcsTransforms(', 1)[0]
VALIDATE = S.split('static void ValidateWeldRcsConfig(', 1)[1].split('static void ValidateWeldFilteredBindings(', 1)[0]
COPY = S.split('static ConfigNode CopyWeldEngineModule(', 1)[1].split('static List<WeldSource> PrepareWeld(', 1)[0]

class WeldRcsTransforms(unittest.TestCase):
    def test_stock_and_fx_independent(self):
        self.assertIn('return type == "ModuleRCS" || type == "ModuleRCSFX";', S)
        self.assertIn('if (IsWeldRcs(module)) continue;', S)
        self.assertIn('IsWeldRcs(m) && RetainWeldConfigModule(source, m)', PLAN)
        self.assertIn('if (removeFunctionality) return;', PLAN)
        self.assertLess(S.index('ApplySourceInstanceIgnores(source, removeFunctionality);'), S.index('PlanWeldRcsTransforms(result'))

    def test_source_and_controller_names_and_all_nozzles(self):
        for token in ('"weld_rcs_" + index.ToString', 'i.ToString(CultureInfo.InvariantCulture)',
                      'while (!used.Add(renamed))', 's.TransformNames.Values', 's.LegacyTransforms.Select(t => t.Name)',
                      't.GetComponentInParent<Part>() == source.Part', 't.gameObject.activeInHierarchy',
                      'matches.Length == 0', 'source.TransformNames[target] = renamed',
                      'source.RcsThrusterCounts.Add(renamed, matches.Length)'):
            self.assertIn(token, PLAN)
        self.assertIn('weldTransformNames.TryGetValue(t.name, out exportName)', S)
        self.assertIn('TransformRecord(w, exportName, t.localPosition, t.localRotation, t.localScale', S)

    def test_shared_original_nozzle_binding_keeps_position_and_rotation(self):
        for token in ('bool first = bound.Add(target)', 'bool shared =', 'if (first && !shared)',
                      'foreach (Transform t in matches)', 'Parent = t',
                      'Position = Vector3.zero, Rotation = Quaternion.identity, Scale = Vector3.one'):
            self.assertIn(token, PLAN)
        self.assertIn('WriteLegacyTransforms(w, t);', S)
        self.assertIn('source.RcsThrusterNames.TryGetValue(module, out thrusterName)', COPY)
        self.assertIn('copy.SetValue("thrusterTransformName", thrusterName, true)', COPY)

    def test_implicit_default_resolved_from_live_module(self):
        self.assertIn('if (values.Length == 0)', PLAN)
        self.assertIn('WeldInstanceLiveModules(source.Part, source.InstanceIgnores)', PLAN)
        self.assertIn('configs.Length == live.Length && slot >= 0', PLAN)
        self.assertIn('ExponentBinding.FindMember(live[slot].GetType(), "thrusterTransformName")', PLAN)

    def test_fx_groups_shared_and_remapped(self):
        self.assertIn('owners[name].GroupBy(source => identities[source]', S)
        self.assertIn('WeldEffectStanzas(s.Config).Select(WeldSignature)', S)
        self.assertNotIn('"rcs:" + sources.IndexOf(source)', S)
        self.assertIn('RemapWeldEffectReferences(copy, source.EffectNames);', COPY)
        self.assertLess(S.index('PlanWeldRcsTransforms(result'), S.index('PlanWeldAnimations(result'))
        self.assertLess(S.index('PlanWeldRcsTransforms(result'), S.index('PlanWeldEffects(result'))

    def test_final_model_and_edited_config_validation(self):
        self.assertLess(S.index('PlanWeldSkinnedMeshes(result'), S.index('ValidateWeldRcsTransforms(result'))
        self.assertIn('if (count != group.Value)', S)
        self.assertIn('m.GetValues("thrusterTransformName").Length != 1', VALIDATE)
        self.assertIn('Distinct(StringComparer.Ordinal).Count() != thrusters.Length', VALIDATE)
        self.assertIn('!actual.Select(binding).SequenceEqual(expected.Select(binding))', VALIDATE)
        self.assertIn('ValidateWeldRcsConfig(configText, filteredBaseline);', S)

if __name__ == '__main__': unittest.main()
