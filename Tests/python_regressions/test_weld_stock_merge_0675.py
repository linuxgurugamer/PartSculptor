"""Source integration contracts, not an execution of KSP/Unity physics."""
import unittest
from pathlib import Path
from weld_sources import EXPORT_SOURCE, ROOT
SRC = EXPORT_SOURCE
MERGE = SRC.split('static ConfigNode MergeGeneralWeldDefinition(',1)[1].split('static void PlanGeneralWeldModules(',1)[0]
KEY = SRC.split('static string GeneralWeldKey(',1)[1].split('static ConfigNode MergeGeneralWeldDefinition(',1)[0]
TRANSFORM = SRC.split('static void PlanWeldEngineTransforms(',1)[1].split('static void RemapWeldTransformReferences(',1)[0]
PREP = SRC.split('static List<WeldSource> PrepareWeld(',1)[1].split('static Vector3 WeldPoint(',1)[0]
class StockWeldMerge0675(unittest.TestCase):
    def test_command_best_control_and_first_point(self):
        for token in ['"minimumCrew", 0, v => v.Min()', '"requiresPilot", true, false', '"requiresTelemetry", true, false', '"remoteControl", true, true', 'SelectMany(m => m.GetNodes("CONTROLPOINT")).FirstOrDefault()', 'result.RemoveNodes("CONTROLPOINT")', 'result.AddNode(Copy(firstPoint))', '"SASServiceLevel", 0, v => v.Max()', '"multiHop", false, true']:
            self.assertIn(token, MERGE)
        self.assertIn('crewCapacity += p.CrewCapacity;', SRC)
    def test_torque_rates_and_lift(self):
        self.assertIn('new[] { "PitchTorque", "YawTorque", "RollTorque" }', MERGE)
        self.assertIn('modules.Sum(m => ConfigNumber(m, field, 5))', MERGE)
        self.assertIn('group.Sum(r => ConfigNumber(r, "rate", 0))', SRC)
        self.assertIn('modules.Sum(m => ConfigNumber(m, "deflectionLiftCoeff", 1.5))', MERGE)
    def test_storage_and_duplicate_transmitters(self):
        self.assertIn('"storageRange", 1, v => v.Max()', MERGE)
        self.assertIn('"dataIsRecoverable", true, true', MERGE)
        self.assertIn('"evaOnlyStorage", true, false', MERGE)
        registry = (ROOT/'Welding/WeldHandlerRegistry.cs').read_text()
        self.assertRegex(registry, r'AddMerge\(result, "DataTransmitter", "ModuleDataTransmitter", WeldedPartExporter\.MergeWeldDataTransmitter,\s*WeldedPartExporter\.WeldSignature\)')
        self.assertIn('handler.GroupKey(module)', KEY)
        self.assertIn('WeldBool(result, "antennaCombinable", false)', MERGE)
        self.assertIn('power * Math.Pow(modules.Count, exponent)', MERGE)
    def test_dedup_keys_keep_conditions_and_distinct_properties(self):
        for token in ['module.name + "\\n" + type', '"shaderProperty"', '"ShaderProperty"', '"textureQuadName"']:
            self.assertIn(token, KEY)
        self.assertIn('|| SupportsGeneralWeldMerge(type)) continue;', SRC)
        self.assertIn('first.Source.MergedDefinitions.Add(first.Module', SRC)
        self.assertIn('duplicate.Source.MergedModules.Add(duplicate.Module)', SRC)
    def test_transform_partition_and_serialization(self):
        for token in ['"thrustVectorTransformName"', '"gimbalTransformName"', 'source.EngineIdentity', 'owners.GroupBy(source => source.EngineIdentity', 'used.UnionWith(names)', 'while (!used.Add(numbered))', 'source.TransformNames.Add(name, numbered)']:
            self.assertIn(token, TRANSFORM)
        self.assertIn('key += "\\n" + source.EngineIdentity;', SRC)
        self.assertIn('RemapWeldTransformReferences(copy, source.TransformNames);', SRC)
        self.assertIn('value.value = replacement;', SRC)
        self.assertIn('var sources = plan.Sources;', SRC)
        self.assertIn('TransformRecord(w, exportName, mapped.Position', SRC)
        self.assertNotRegex(SRC, r'\bt\.name\s*=(?!=)')
    def test_preview_and_export_shared_plan_and_modifier_accounting(self):
        self.assertLess(PREP.index('PlanWeldEngineTransforms(result'), PREP.index('PlanDuplicateEngineModules(result'))
        self.assertLess(PREP.index('PlanGeneralWeldModules(result'), PREP.index('RetainedWeldModules(p'))
        self.assertIn('omitted.UnionWith(source.MergedModules);', PREP)
        self.assertIn('!source.MergedModules.Contains(module)', SRC)
        self.assertIn('Retained " + type + " combines " + copies', SRC)
        self.assertIn('Engine/gimbal transform:', SRC)
if __name__ == '__main__': unittest.main()
