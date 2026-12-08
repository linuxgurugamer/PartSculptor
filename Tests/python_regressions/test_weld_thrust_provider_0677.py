"""Source-level contracts for zero-based all-module index remapping (not KSP execution)."""
import unittest
from pathlib import Path

SRC = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
PLAN = SRC.split('static void PlanWeldThrustProviderIndices(', 1)[1].split('static void RemapWeldThrustProviderIndex(', 1)[0]
COPY = SRC.split('static ConfigNode CopyWeldEngineModule(', 1)[1].split('static List<WeldSource> PrepareWeld(', 1)[0]
PREP = SRC.split('static List<WeldSource> PrepareWeld(', 1)[1].split('static Vector3 WeldPoint(', 1)[0]

class WeldThrustProvider0677(unittest.TestCase):
    def test_zero_based_all_module_order(self):
        self.assertIn('return type == "ModuleEngines" || type == "ModuleEnginesFX";', SRC)
        self.assertIn('int nextIndex = 0;', PLAN)
        self.assertIn('foreach (ConfigNode module in WeldConfigModules(source.Config))', PLAN)
        self.assertIn('if (!RetainWeldConfigModule(source, module)) continue;', PLAN)
        self.assertIn('if (IsWeldEngine(module)) source.WeldEngineIndices.Add(module, nextIndex);', PLAN)
        self.assertIn('++nextIndex;', PLAN)
        self.assertIn('!source.MergedModules.Contains(module)', PLAN)
        self.assertIn('if (RetainWeldConfigModule(source, module))', SRC)
        self.assertLess(PREP.index('PlanGeneralWeldModules(result, removeFunctionality);'), PREP.rindex('PlanWeldThrustProviderIndices(result, removeFunctionality);'))
        self.assertLess(PREP.index('PlanDuplicateEngineModules(result, removeFunctionality);'), PREP.index('PlanWeldThrustProviderIndices(result, removeFunctionality);'))
        self.assertLess(PREP.index('PlanWeldThrustProviderIndices(result, removeFunctionality);'), PREP.index('PlanGeneralWeldModules(result, removeFunctionality);'))

    def test_duplicate_and_multimode_mapping(self):
        self.assertIn('if (engine) source.DuplicateEngineProviders.Add(module, first);', SRC)
        self.assertIn('duplicate.Value.Source.WeldEngineIndices[duplicate.Value.Module]', PLAN)
        self.assertIn('ConfigNode[] modules = WeldConfigModules(source.Config).ToArray();', PLAN)
        self.assertIn('source.ThrustProviderIndices.Add(module, finalIndex);', PLAN)

    def test_default_invalid_and_static_paths(self):
        self.assertIn('if (removeFunctionality) return;', PLAN)
        self.assertIn('raw == null && module.GetValue("name") != "ModuleSurfaceFX"', PLAN)
        self.assertIn('int.TryParse(raw ?? "0"', PLAN)
        self.assertIn('localIndex < 0 || localIndex >= modules.Length || !IsWeldEngine(modules[localIndex])', PLAN)
        self.assertIn('source.WeldEngineIndices.TryGetValue(modules[localIndex], out finalIndex)', PLAN)
        self.assertIn('source.ThrustProviderWarnings.Clear();', PLAN)
        self.assertIn('source.ThrustProviderWarnings.Add(', PLAN)
        self.assertIn('comment("Thrust provider warning:', SRC)

    def test_copy_and_merge_use_remapped_binding(self):
        self.assertIn('RemapWeldThrustProviderIndex(copy, source, module);', COPY)
        self.assertIn('copy.SetValue("thrustProviderModuleIndex", index.ToString(CultureInfo.InvariantCulture), true);', SRC)
        self.assertIn('RemapWeldThrustProviderIndex(mapped, source, module);', SRC)
        self.assertIn('key += "\\nprovider=" + providerIndex.ToString(CultureInfo.InvariantCulture);', SRC)
        self.assertNotIn('module.SetValue("thrustProviderModuleIndex"', SRC)

if __name__ == '__main__':
    unittest.main()
