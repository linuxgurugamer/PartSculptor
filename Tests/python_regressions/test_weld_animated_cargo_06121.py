"""Offline source-integration checks; actual KSP clip sampling requires Unity."""
from pathlib import Path
import unittest
R = Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE
S = EXPORT_SOURCE
PLAN = S.split('static void PlanWeldAnimations(',1)[1].split('static void PlanWeldCargoBays(',1)[0]
BAY = S.split('static void PlanWeldCargoBays(',1)[1].split('static void ValidateWeldAnimationConfig(',1)[0]
PREP = S.split('static List<WeldSource> PrepareWeld(',1)[1].split('static Vector3 WeldPoint(',1)[0]
WRITER = S.split('internal sealed partial class StaticMuWriter',1)[1]
class AnimatedCargoWeld(unittest.TestCase):
    def test_independent_controllers_retain_all_bindings(self):
        for token in ['groups.Add(group)', 'source.GeneralModuleCopies.Add(module, 1)',
                      'source.MergedDefinitions.Add(module, definition)', 'group.Bindings.AddRange(bindings)',
                      'source.AnimationProviders.Add(module, group)', 'source.OwnedAnimationGroups.Add(group)']:
            self.assertIn(token, PLAN)
        self.assertNotIn('source.MergedModules.Add(module)', PLAN)
        self.assertIn('if (IsWeldAnimationModule(module) || IsWeldCargoBay(module) || IsWeldAnimationGroup(module)) continue;', S)
    def test_clip_names_layers_and_ids(self):
        for token in ['name = stem + "_" + (++suffix).ToString', 'definition.AddValue("animationName", group.Name)',
                      'definition.SetValue("layer", groups.Count', 'SetValue("moduleID", unique, true)']:
            self.assertIn(token, PLAN)
    def test_cargo_bays_keep_individual_regions_and_indices(self):
        for token in ['if (!RetainWeldConfigModule(source, module)) continue;', 'finalIndices.Add(group, index)',
                      'source.AnimationProviders.TryGetValue(modules[localIndex], out group)',
                      'definition.SetValue("DeployModuleIndex", finalIndex.ToString',
                      'definition.SetValue("lookupCenter", Vector(WeldPoint(source, center)), true)',
                      '"nodeInnerAftID", "nodeInnerForeID", "nodeOuterAftID", "nodeOuterForeID"',
                      'source.MergedDefinitions.Add(bay, definition)']:
            self.assertIn(token, BAY)
        self.assertNotIn('source.MergedModules.Add(bay)', BAY)
        self.assertLess(PREP.index('PlanWeldB9Modules(result'), PREP.index('PlanWeldCargoBays(result'))
        self.assertLess(PREP.index('PlanWeldAnimations(result'), PREP.index('PlanDuplicateEngineModules(result'))
    def test_static_welds_skip_animation_plans(self):
        self.assertIn('if (removeFunctionality) return;', PLAN)
        self.assertIn('if (removeFunctionality) return;', BAY)
        self.assertIn('if (groups.Length == 0) return;', WRITER)
    def test_native_animation_record_paths_and_keys(self):
        for token in ['AnimationRecord = 2', 'w.Write(AnimationRecord); w.Write(groups.Length);',
                      'MorphedPartExporter.WeldWrapperName(source, sourceIndex)',
                      'MorphedPartExporter.WeldExportTransformName(source, t)',
                      'w.Write(curve.Path); w.Write(curve.Property);', 'w.Write(curve.Times.Length);',
                      'F(w, curve.Times[i]); F(w, curve.Values[i]); F(w, incoming); F(w, outgoing); w.Write(0);',
                      'w.Write(groups[0].Name); w.Write((byte)0);']:
            self.assertIn(token, WRITER)
    def test_sample_isolated_and_moving_colliders(self):
        for token in ['new GameObject(binding.Animation.transform.name)', 'binding.Clip.SampleAnimation(root,',
                      'UnityEngine.Object.DestroyImmediate(root)', 'binding.Source.AnimatedWeldTransforms.Add(node.Source)',
                      'Quaternion.Dot(previous, q)', 'source.AnimatedWeldTransforms.Any(',
                      'recovered active animated solid collider', 'if (!exportColliders.ContainsKey(container))']:
            self.assertIn(token, WRITER)
        self.assertNotIn('SampleAnimation(binding.Source.Part.gameObject', WRITER)
        self.assertLess(WRITER.index('PrepareWeldAnimationCurves(sources)'), WRITER.index('PrepareExportColliders(source.Model)'))
    def test_invalid_bindings_are_rejected(self):
        for token in ['no usable live legacy Animation clip', 'does not reference a retained ModuleAnimateGeneric',
                      'ValidateWeldAnimationConfig(configText, sources, removeFunctionality)', 'modules[provider].GetValue("animationName") != providers[i]',
                      'changes object activation; inactive geometry is not exported', 'Overlapping animation bindings']:
            self.assertIn(token, S)
if __name__ == '__main__': unittest.main()
