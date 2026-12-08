"""Source contracts for weld consolidation; KSP runtime behavior requires flight tests."""
import unittest
from pathlib import Path

SRC = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
TYPES = SRC.split('static readonly HashSet<string> GeneralWeldMergeTypes', 1)[1].split('static bool IsGeneralWeldMerge(', 1)[0]
KEY = SRC.split('static string GeneralWeldKey(', 1)[1].split('static ConfigNode MergeGeneralWeldDefinition(', 1)[0]
MERGE = SRC.split('static ConfigNode MergeGeneralWeldDefinition(', 1)[1].split('static void PlanGeneralWeldModules(', 1)[0]
RATES = SRC.split('static bool IsWeldRateResource(', 1)[1].split('static string GeneralWeldKey(', 1)[0]
PLAN = SRC.split('static void PlanGeneralWeldModules(', 1)[1].split('static void PlanDuplicateEngineModules(', 1)[0]
DUP = SRC.split('static void PlanDuplicateEngineModules(', 1)[1].split('static ConfigNode CopyWeldEngineModule(', 1)[0]

class ThrottleAlternator0676(unittest.TestCase):
    def test_both_types_use_general_plan_not_engine_dedup(self):
        for name in ('FXModuleAnimateThrottle', 'ModuleAlternator'):
            self.assertIn('"' + name + '"', TYPES)
        self.assertIn('|| IsGeneralWeldMerge(type)) continue;', DUP)
        self.assertIn('foreach (ConfigNode module in WeldConfigModules(source.Config))', PLAN)
        self.assertIn('duplicate.Source.MergedModules.Add(duplicate.Module)', PLAN)

    def test_throttle_merge_requires_matching_settings_and_exported_bindings(self):
        self.assertIn('if (type == "FXModuleAnimateThrottle") return key + "\\n" + WeldSignature(module);', KEY)
        self.assertIn('RemapWeldTransformReferences(mapped, source.TransformNames);', PLAN)
        self.assertIn('key = GeneralWeldKey(mapped);', PLAN)
        self.assertIn('ConfigNode result = Copy(modules[0]);', MERGE)
        fx = MERGE.split('case "FXModuleAnimateThrottle":', 1)[1].split('case "ModuleAlternator":', 1)[0]
        self.assertIn('break;', fx)
        self.assertNotIn('SetValue(', fx)

    def test_alternator_adds_output_rates_per_resource_and_condition(self):
        self.assertIn('string key = module.name + "\\n" + type;', KEY)
        alt = MERGE.split('case "ModuleAlternator":', 1)[1].split('case "ModuleScienceContainer":', 1)[0]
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
