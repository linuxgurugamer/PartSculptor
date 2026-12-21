"""Source integration contracts for shared transform mapping and clip sampling."""
import unittest
from weld_sources import FILES, ROOT, EXPORT_SOURCE

BUILD = (ROOT / 'Welding/WeldPlanBuilder.cs').read_text()
NODE = (ROOT / 'Welding/WeldTransformPlan.cs').read_text()
MAP = FILES['WeldTransformMapper']
CLIP = FILES['StaticMuWriter.Animations']
WRITER = FILES['StaticMuWriter.Welded']
TRANSFORMS = BUILD.split('static void ProcessTransforms(', 1)[1].split('static void ProcessAnimations(', 1)[0]
ANIMATIONS = BUILD.split('static void ProcessAnimations(', 1)[1].split('static void ProcessEffects(', 1)[0]


class WeldStages077(unittest.TestCase):
    def test_writer_and_builder_use_same_map(self):
        self.assertIn('BuildWeldTransformMap(plan.Sources[i], i, plan)', TRANSFORMS)
        self.assertNotIn('BuildWeldTransformMap(', WRITER)
        self.assertIn('source.TransformMap.Add(node, entry)', MAP)
        self.assertIn('OutputName = WeldExportTransformName(source, node)', MAP)
        self.assertIn('currentWeldSource.TransformMap[t]', EXPORT_SOURCE)
        self.assertIn('mapped.Position, mapped.Rotation, mapped.Scale', EXPORT_SOURCE)
        self.assertIn('effect.Mapping.OutputName', WRITER)
        self.assertIn('OutputName = WeldWrapperName(source, index)', MAP)

    def test_inactive_and_foreign_nodes(self):
        self.assertIn('part != null && part != source.Part', MAP)
        self.assertIn('Include = parent.Include && node.gameObject.activeInHierarchy', MAP)
        self.assertIn('!Include ? null', NODE)
        self.assertIn('plan.Transforms.Where(t => t.Include)', TRANSFORMS)
        self.assertIn('parent.OriginalPath + "/" + node.name', MAP)

    def test_groups_and_missing_local_bindings(self):
        self.assertIn('m.ProducesModule && m.OutputConfig != null', TRANSFORMS)
        self.assertIn('WeldModuleTransformTargets(module.OutputConfig)', TRANSFORMS)
        self.assertIn('owners.Contains(t.Owner)', TRANSFORMS)
        self.assertIn('target.TransformGroup = name', TRANSFORMS)
        self.assertIn('module.Transforms.Add(target)', TRANSFORMS)
        self.assertIn('Code = "TRANSFORM001"', TRANSFORMS)
        self.assertIn('Part = module.Owner, Module = module', TRANSFORMS)

    def test_animated_siblings_follow_generated_parent(self):
        self.assertIn('Parent.OutputPath + "/" + OutputName', NODE)
        self.assertIn('node.Parent = wrapper', MAP)
        self.assertIn('AddWeldAnimationParents(source, plan)', ANIMATIONS)
        self.assertNotIn('AddWeldAnimationParents(source, null)', CLIP)
        self.assertIn('curve.Path != curve.Target.OutputPath', ANIMATIONS)

    def test_emissive_light_and_transform_targets(self):
        self.assertEqual(CLIP.count('Target = WeldCurveTarget(binding.Source, node.Source)'), 2)
        self.assertIn('BindingType = channel.BindingType', CLIP)
        self.assertIn('SampleWeldGroup(plan.Sources, group)', ANIMATIONS)
        self.assertIn('plan.AnimationCurves.Add(group, samples)', ANIMATIONS)
        self.assertIn('BindingType = curve.BindingType, KeyCount = curve.Times.Length', ANIMATIONS)
        self.assertIn('animation.Targets.Add(curve.Target)', ANIMATIONS)
        self.assertIn('Module = controller', ANIMATIONS)

    def test_deployment_dependencies_and_frozen_pose(self):
        self.assertIn('ConfigField = group.ConfigField', ANIMATIONS)
        self.assertIn('item.Dependencies.Any', ANIMATIONS)
        self.assertIn('owner.Modules.Where(m => m.ProducesModule)', ANIMATIONS)
        self.assertIn('OwnedAnimationGroups.RemoveAll(group => !RetainWeldConfigModule', FILES['WeldPlan'])
        frozen = ANIMATIONS.split('static void RecordFrozenAnimations(', 1)[1]
        self.assertIn('session.FreezeSolarPanels', frozen)
        self.assertIn('Include = false, Frozen = true', frozen)
        self.assertNotIn('SampleWeldGroup', frozen)
        self.assertNotIn('OwnedAnimationGroups.Add', frozen)
