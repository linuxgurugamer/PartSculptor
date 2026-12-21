"""Integration contracts for weld decision order and working-node bindings."""
import unittest
from weld_sources import FILES, ROOT

BUILDER = (ROOT / 'Welding/WeldPlanBuilder.cs').read_text()
POLICY = BUILDER.split('static void ApplyModuleExclusions(', 1)[1].split('static void ProcessModules(', 1)[0]
PROCESSOR = FILES['WeldModuleProcessor']
FILTER = PROCESSOR.split('static void ApplySourceInstanceIgnores(', 1)[1].split('static void ApplyUserIgnoredWeldModules(', 1)[0]
BIND = PROCESSOR.split('internal static void RecordModuleBindings(', 1)[1].split('static bool RetainWeldConfigModule(', 1)[0]


class WeldStages076(unittest.TestCase):
    def test_first_matching_rule_wins(self):
        rules = ['Compatibility', 'VisualOnly', 'RemoveFunctionality', 'Configuration', 'Group', 'Instance', 'Default']
        positions = [POLICY.index('WeldModuleRule.' + rule) for rule in rules]
        self.assertEqual(positions, sorted(positions))
        for clause in ['rule?.MandatoryOmission', 'session.RemoveFunctionality',
                       'PartSculptorWhiteBlacklist.IgnoreModule', 'WeldInstanceIgnores.IsTypeIgnored',
                       'session.Exclusions.Omits']:
            self.assertIn('else if (' + clause, POLICY)
        self.assertIn('item.UserOverride = rule == WeldModuleRule.Group || rule == WeldModuleRule.Instance;', BUILDER)
        self.assertIn('item.Rule = rule;', BUILDER)
        self.assertIn('item.Reason = reason;', BUILDER)

    def test_one_filter_before_rebasing(self):
        for token in ('ignored.UnionWith(source.ExcludedSlots)', 'IsIgnoredWeldModule(pair.Value)',
                      'WeldInstanceIgnores.IsTypeIgnored(type, source.InstanceIgnores.Types)'):
            self.assertLess(FILTER.index(token), FILTER.index('var retained ='))
        self.assertIn('entry.Key == original[index].Key', FILTER)
        self.assertNotIn('RemoveIgnoredWeldModules(source.Config)', FILES['WeldPlan'])
        self.assertIn('ActiveWeldModules(source.Part, source.Part.partInfo.partConfig, source.InstanceIgnores).Where(IsWeldAnimationGroup)', FILES['WeldAnimationProcessor'])

    def test_visual_and_static_parts_bypass_functional_checks(self):
        prep = FILES['WeldPlan']
        self.assertIn('removeFunctionality ? null : WeldControlSurfaceSelectionError', prep)
        self.assertIn('if (!removeFunctionality) ValidateWeldEngineConfigs(result)', prep)
        self.assertIn('if (!removeFunctionality && freezeSolar)', prep)
        self.assertIn('HasWeldCompound(part) || HasWeldVisualOnlyPart(part)) return Enumerable.Empty<PartModule>()', PROCESSOR)
        self.assertIn('if (!module.ParticipatesInValidation || !row.Errors.TryGetValue', FILES['WeldDiagnostics'])

    def test_sibling_rcs_and_shared_effects(self):
        self.assertIn('controllers.Length == drivers.Length && ignored.Contains(controllers[i].Key)', FILTER)
        self.assertIn('source.OrphanedDrivers.Add(drivers[i].Key)', FILTER)
        self.assertLess(FILTER.index('orphaned.ExceptWith(retained.SelectMany'), FILTER.index('stanza.RemoveNode(group)'))
        self.assertIn('controller.Dependencies.Add(drivers[i])', BIND)
        self.assertIn('node == group.Module', BUILDER)
        self.assertIn('consumer.Animations.Add(animation)', BUILDER)
        self.assertIn('WeldEffectReferences(item.OutputConfig).Contains(effect.OutputName)', FILES['WeldEffectsProcessor'])
        self.assertIn('effect.Consumers.Add(item)', FILES['WeldEffectsProcessor'])

    def test_dependencies_and_output_use_planned_nodes(self):
        self.assertIn('item.OutputConfig = CopyWeldEngineModule(source, node)', BIND)
        self.assertIn('m.OriginalModuleIndex == index', BIND)
        self.assertIn('dependency = dependency.MergeTarget ?? dependency', BIND)
        self.assertIn('dependency.ProducesModule && dependency != item', BIND)
        self.assertIn('item.Dependencies.Add(parent)', BIND)
        self.assertIn('source.MergeProviders.TryGetValue(pair.Key, out provider)', BIND)
        self.assertIn('duplicate.Source.MergeProviders.Add(duplicate.Module, first)', FILES['WeldResourceProcessor'])
        self.assertIn('other.MergeTarget = target', BUILDER)
        self.assertIn('target.OutputConfig = inventory', BUILDER)

    def test_inventory_is_synthesized_and_variants_are_baked(self):
        self.assertIn('!WeldRules.IsInventory(item.ModuleName)', POLICY)
        self.assertIn('rule?.Action == WeldModuleAction.Bake', POLICY)
        self.assertIn('WeldModuleRule.Configuration, WeldModuleAction.Bake', POLICY)
        self.assertIn('session.SumInventories, session.Exclusions', BUILDER)
        self.assertIn('var decision = instance.Decision;', FILES['WeldWindow'])
        self.assertIn('decision.Reason', FILES['WeldWindow'])
