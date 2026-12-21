"""Source contracts for weld consolidation; KSP runtime behavior requires flight tests."""
import unittest
from pathlib import Path

from weld_sources import EXPORT_SOURCE
SRC = EXPORT_SOURCE
from weld_sources import ROOT
REG = (ROOT/"Welding/WeldHandlerRegistry.cs").read_text()
TYPES = (ROOT.parent/'GameData/PartSculptor/Rules.cfg').read_text()
KEY = SRC.split('static string GeneralWeldKey(', 1)[1].split('static ConfigNode MergeGeneralWeldDefinition(', 1)[0]
MERGE = SRC.split('static ConfigNode MergeGeneralWeldDefinition(', 1)[1].split('static void PlanGeneralWeldModules(', 1)[0]
RATES = SRC.split('static bool IsWeldRateResource(', 1)[1].split('static string GeneralWeldKey(', 1)[0]
PLAN = SRC.split('static void PlanGeneralWeldModules(', 1)[1].split('static void PlanDuplicateEngineModules(', 1)[0]
DUP = SRC.split('static void PlanDuplicateEngineModules(', 1)[1].split('static ConfigNode CopyWeldEngineModule(', 1)[0]

class ThrottleAlternator0676(unittest.TestCase):
    def test_both_types_use_general_plan_not_engine_dedup(self):
        for name, handler in (('FXModuleAnimateThrottle', 'AnimateThrottle'), ('ModuleAlternator', 'Alternator')):
            self.assertIn('module = ' + name + '\n        action = Merge\n        handler = ' + handler, TYPES)
        self.assertIn('|| SupportsGeneralWeldMerge(type)) continue;', DUP)
        self.assertIn('foreach (ConfigNode module in WeldConfigModules(source.Config))', PLAN)
        self.assertIn('duplicate.Source.MergedModules.Add(duplicate.Module)', PLAN)

    def test_throttle_merge_requires_matching_settings_and_exported_bindings(self):
        self.assertRegex(REG, r'AddMerge\(result, "AnimateThrottle", "FXModuleAnimateThrottle", WeldedPartExporter\.MergeWeldFirst,\s*WeldedPartExporter\.WeldSignature, mapBindingsBeforeGrouping: true\)')
        self.assertIn('if (handler.MapBindingsBeforeGrouping)', PLAN)
        self.assertIn('handler.GroupKey(module)', KEY)
        self.assertIn('RemapWeldTransformReferences(mapped, source.TransformNames);', PLAN)
        self.assertIn('key = GeneralWeldKey(mapped, handler);', PLAN)
        self.assertIn('ConfigNode result = Copy(modules[0]);', MERGE)
        fx = MERGE.split('static void MergeWeldFirst(', 1)[1].split('static void MergeWeldCommand(', 1)[0]
        self.assertIn('first compatible copy unchanged', fx)
        self.assertNotIn('SetValue(', fx)

    def test_alternator_adds_output_rates_per_resource_and_condition(self):
        self.assertIn('string key = module.name + "\\n" + type;', KEY)
        alt = MERGE.split('static void MergeWeldAlternator(', 1)[1].split('static void MergeWeldScienceContainer(', 1)[0]
        self.assertIn('MergeWeldResourceRates(result, modules, true);', alt)
        self.assertIn('modules.SelectMany(m => m.nodes.Cast<ConfigNode>()', RATES)
        self.assertIn('Header = r.name, Resource = r.GetValue("name") ?? ""', RATES)
        self.assertIn('node.name.StartsWith("RESOURCE:", StringComparison.Ordinal)', RATES)
        self.assertIn('group.Sum(r => ConfigNumber(r, "rate", 0))', RATES)
        self.assertIn('result.RemoveNodes(header);', RATES)
        self.assertIn('result.AddNode(resource);', RATES)
        self.assertIn('bool includeConditional = false', RATES)

    def test_report_and_static_mode(self):
        self.assertIn('if (removeFunctionality) return;', PLAN)
        self.assertIn('Output resource rates summed by resource and condition.', SRC)
        self.assertIn('Identical throttle animation definitions retained once.', SRC)

if __name__ == '__main__':
    unittest.main()
