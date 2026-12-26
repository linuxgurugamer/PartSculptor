"""Registry integration contracts. Live KSP merge scenarios are in Tests/WeldHandlers.md."""
import re
import unittest
from weld_sources import ROOT, FILES, method

REG = (ROOT / 'Welding/WeldHandlerRegistry.cs').read_text()
PROCESSOR = FILES['WeldModuleProcessor']
SYSTEM_HEAT = (ROOT / 'Welding/Processing/WeldSystemHeatProcessor.cs').read_text()
RULES = (ROOT / 'Welding/WeldRules.cs').read_text()
CFG = (ROOT.parent / 'GameData/PartSculptor/Rules.cfg').read_text()
EXPECTED = {
    'ModuleCommand': ('Command', 'MergeWeldCommand'),
    'ModuleSAS': ('SAS', 'MergeWeldSAS'),
    'ModuleProbeControlPoint': ('ProbeControlPoint', 'MergeWeldProbeControlPoint'),
    'ModuleReactionWheel': ('ReactionWheel', 'MergeWeldReactionWheel'),
    'ModuleColorChanger': ('ColorChanger', 'MergeWeldFirst'),
    'ModuleScienceContainer': ('ScienceContainer', 'MergeWeldScienceContainer'),
    'ModuleDataTransmitter': ('DataTransmitter', 'MergeWeldDataTransmitter'),
    'ModuleLiftingSurface': ('LiftingSurface', 'MergeWeldLiftingSurface'),
    'FlagDecal': ('FlagDecal', 'MergeWeldFirst'),
    'FXModuleAnimateThrottle': ('AnimateThrottle', 'MergeWeldFirst'),
    'ModuleAlternator': ('Alternator', 'MergeWeldAlternator'),
    'ModuleSystemHeatRadiator': ('SystemHeatRadiator', 'MergeWeldSystemHeatRadiator'),
}


class RegisteredMergeHandlers750(unittest.TestCase):
    def test_each_shipped_merge_rule_selects_registered_callback(self):
        registrations = re.findall(
            r'AddMerge\(result, "(\w+)", "(\w+)", WeldedPartExporter\.(\w+)', REG)
        self.assertEqual(len(registrations), len(EXPECTED))
        self.assertEqual({module: (handler, callback) for handler, module, callback in registrations},
                         EXPECTED)
        for module, (handler, callback) in EXPECTED.items():
            with self.subTest(module=module):
                self.assertIn(f'module = {module}\n        action = Merge\n        handler = {handler}', CFG)
                self.assertIn(f'internal static void {callback}(ConfigNode result, IList<ConfigNode> modules)', PROCESSOR + SYSTEM_HEAT)
        self.assertNotRegex(CFG, r'(?m)^\s*handler = General\s*$')
        self.assertNotIn('GeneralMergeHandler(', PROCESSOR)

    def test_legacy_alias_inference_and_wrong_schema_rejection(self):
        resolve = method(REG, 'static void Resolve(')
        self.assertIn('else if (rule.Action == WeldModuleAction.Merge)', resolve)
        self.assertIn('var capability = MergeCapability(rule.Module);', resolve)
        self.assertIn('if (capability == null)', resolve)
        self.assertIn('required = capability.Name;', resolve)
        self.assertIn('if (requested.Equals("General", StringComparison.OrdinalIgnoreCase))\n                            requested = required;', resolve)
        self.assertIn('requested.Length != 0 && !requested.Equals(required, StringComparison.OrdinalIgnoreCase)', resolve)
        self.assertIn('requested = required;', resolve)
        self.assertIn('!registration.Accepts(rule)', resolve)
        self.assertIn('rule.Handler = registration.Name;', resolve)
        add = method(REG, 'static void AddMerge(')
        self.assertIn('Exact(r) && r.Action == WeldModuleAction.Merge &&', add)
        self.assertIn('r.Module == moduleName', add)
        self.assertIn('if (rule.Module == WeldRules.InventoryModuleName)\n                        required = "Inventory";', resolve)
        self.assertIn('WeldHandlerRegistry.Resolve(rule, handler)', RULES)

    def test_plan_dispatch_is_based_on_resolved_handler_not_module_type(self):
        get = method(REG, 'static Registration MergeHandler(')
        for token in ('rule.Action == WeldModuleAction.Merge', 'handlers.TryGetValue(rule.Handler, out registration)',
                      'registration.Merge != null', 'registration.Accepts(rule)'):
            self.assertIn(token, get)
        plan = method(PROCESSOR, 'static void PlanGeneralWeldModules(')
        self.assertIn('WeldHandlerRegistry.MergeHandler(rule)', plan)
        self.assertIn('new GeneralWeldGroup { Handler = handler }', plan)
        self.assertIn('var handler = entry.Handler;', plan)
        self.assertIn('MergeGeneralWeldDefinition(group.Select(g => g.Module).ToList(), handler)', plan)
        self.assertIn('first.Source.MergedDefinitions.Add(first.Module, definition)', plan)
        self.assertIn('duplicate.Source.MergeProviders.Add(duplicate.Module, first)', plan)
        self.assertNotIn('rule.Handler == "General"', plan)
        for module in EXPECTED:
            self.assertNotIn(f'"{module}"', plan)
        merge = method(PROCESSOR, 'static ConfigNode MergeGeneralWeldDefinition(')
        self.assertLess(merge.index('Copy(modules[0])'), merge.index('handler.Merge(result, modules)'))

    def test_grouping_and_retained_color_changer_finalization(self):
        key = method(PROCESSOR, 'static string GeneralWeldKey(')
        self.assertIn('module.name + "\\n" + type', key)
        self.assertIn('handler.GroupKey(module)', key)
        self.assertNotIn('if (type ==', key)
        plan = method(PROCESSOR, 'static void PlanGeneralWeldModules(')
        for token in ('handler.MapBindingsBeforeGrouping', 'RemapWeldTransformReferences(mapped, source.TransformNames)',
                      'RemapWeldEffectReferences(mapped, source.EffectNames)', 'RemapWeldThrustProviderIndex(mapped, source, module)',
                      'GeneralWeldKey(mapped, handler)', 'source.ThrustProviderIndices.TryGetValue(module, out providerIndex)',
                      'capability?.FinalizeDefinition == null', 'groups.Add("retain:"', 'group.Count > 1 ?',
                      ': Copy(first.Module)', 'handler.FinalizeDefinition?.Invoke(definition, group, sources, used)'):
            self.assertIn(token, plan)
        self.assertIn('finalizeDefinition: WeldedPartExporter.ScopeWeldColorChanger', REG)

    def test_engine_copy_isolation_independent_of_rule_action(self):
        lookup = method(REG, 'static Registration MergeCapability(')
        self.assertIn('mergeModules.TryGetValue(moduleName, out registration)', lookup)
        self.assertNotIn('WeldRules.Find', lookup)
        self.assertIn('if (registration.Merge != null) result.Add(registration.MergeModule, registration)', REG)
        self.assertIn('SupportsGeneralWeldMerge(string type) => WeldHandlerRegistry.MergeCapability(type) != null', PROCESSOR)
        self.assertIn('|| SupportsGeneralWeldMerge(type)) continue;', PROCESSOR)


if __name__ == '__main__':
    unittest.main()
