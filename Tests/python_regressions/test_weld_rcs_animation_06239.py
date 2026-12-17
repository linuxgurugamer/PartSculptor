"""RCS clip planning and serialization source contracts. Playback requires KSP."""
import unittest
from pathlib import Path

root = Path(__file__).resolve().parents[2] / 'PartSculptor'
from weld_sources import EXPORT_SOURCE
src = EXPORT_SOURCE
plan = src.split('static void PlanWeldAnimations(',1)[1].split('static void NumberWeldAnimationActions(',1)[0]

class WeldRcsAnimation(unittest.TestCase):
    def test_optional_animation(self):
        self.assertIn('!string.IsNullOrWhiteSpace(module.GetValue("animationName"))', src)
        self.assertEqual(src.count('return IsAnimatedWeldRcs(module) ||'), 2)
        self.assertIn('if (removeFunctionality) return;', plan)
        self.assertIn('if (!RetainWeldConfigModule(source, module)) continue;', plan)

    def test_independent_groups_and_reserved_suffixes(self):
        for token in ['if (!isRcs && !isLight && (string.IsNullOrEmpty(originalName)',
                      'if (!isRcs && !resolvedNames.Add(actualName))',
                      'source.OwnedAnimationGroups.Add(group)', 'group.Bindings.AddRange(bindings)',
                      'reservedNames.Contains(name) || !usedNames.Add(name)',
                      'definition.AddValue("animationName", group.Name)',
                      'if (IsAnimatedWeldRcs(group.Module)) continue;',
                      'if (!isRcs) source.AnimationProviders.Add(module, group)']:
            self.assertIn(token, plan)
        self.assertIn('w.Write(group.Name);', src)

    def test_preview_and_loaded_clip_validation(self):
        check = src.split('static void ValidateWeldRcsConfig(',1)[1].split('static void ValidateWeldFilteredBindings(',1)[0]
        self.assertIn('m.GetValues("animationName")', check)
        self.assertIn('actual.Select(binding).SequenceEqual(expected.Select(binding))', check)
        self.assertIn('MorphedPartExporter.IsAnimatedWeldRcs(group)', (root/'PartSculptor.cs').read_text())
        self.assertIn('SelectMany(MorphedPartExporter.WeldConfiguredAnimationNames)', (root/'WeldedRuntimeLoader.cs').read_text())

    def test_fx_driver_is_independent_of_nozzle_count(self):
        self.assertIn('type == "FXModuleAnimateRCS"', src)
        self.assertIn('IsWeldRcs(module) || IsRcsAnimationDriver(module.GetValue("name"))', src)
        self.assertIn('if (IsRcsAnimationDriver(type)) continue;', src)
        self.assertIn('var thrusters = actual.Where(IsWeldRcs).ToArray()', src)
        self.assertIn('IsWeldRcs(m) || IsRcsAnimationDriver(m.GetValue("name"))', src)

    def test_fx_curves_follow_exported_source_and_material(self):
        self.assertIn('IsWeldLightModule(group.Module) || MorphedPartExporter.IsAnimatedWeldRcs(group.Module)', src)
        self.assertIn('if (sampleLight) PrepareWeldLightSamples(nodes)', src)
        self.assertIn('WeldAnimationPath(binding.Source, node.Source, sourceIndex)', src)
        self.assertIn('MorphedPartExporter.WeldExportTransformName(source, t)', src)
        self.assertIn('segments.Add(MorphedPartExporter.WeldWrapperName(source, sourceIndex))', src)
