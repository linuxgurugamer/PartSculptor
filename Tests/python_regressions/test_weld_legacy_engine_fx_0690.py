"""Source contracts for native legacy engines; effect placement requires KSP testing."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE
SRC = EXPORT_SOURCE
COPY = SRC.split('static ConfigNode CopyWeldEngineModule(', 1)[1].split('static List<WeldSource> PrepareWeld(', 1)[0]
VALUES = SRC.split('static string[] WeldNativeValues(', 1)[1].split('static void WeldDefault(', 1)[0]
class NativeEngineFX06181(unittest.TestCase):
    def test_conversion_removed(self):
        for token in ('PlanLegacyWeldEffects', 'CopyLegacyWeldEffects', 'LegacyEngineFXConverter', 'LegacyEngineEffectFields', 'ConvertedLegacyValues', 'CreateLegacyWeldTransform'):
            self.assertNotIn(token, SRC)
        self.assertNotIn('copy.SetValue("name", "ModuleEnginesFX"', COPY)
        self.assertFalse((ROOT/'PartSculptor/LegacyEngineFXConverter.cs').exists())
        self.assertNotIn('LegacyEngineFXConverter.cs', (ROOT/'PartSculptor/PartSculptor.csproj').read_text())
    def test_native_engine_copy_and_consolidation(self):
        self.assertIn('Copy(merged) : Copy(module)', COPY)
        self.assertIn('Number(thrust * copies)', COPY)
        self.assertIn('source.EngineHeatTotals.TryGetValue(module, out heat)', COPY)
        self.assertIn('PreserveWeldEnginePropellants(source, removeFunctionality, syncColliders)', SRC)
        self.assertIn('modules.Any(m => m.GetValue("name") == "ModuleEngines")', SRC)
    def test_native_effect_values_and_static_filter(self):
        self.assertIn('return source.Config.GetValues(key);', VALUES)
        self.assertIn('!IsNativeEngineEffect(v)', VALUES)
        self.assertIn('if (first.Length == 0 || !seen.Add(key)) continue;', VALUES)
        self.assertIn('CopyWeldValues(cfg, sources, removeFunctionality);', SRC)
    def test_existing_effects_and_shared_reference_transforms(self):
        self.assertIn('foreach (ConfigNode stanza in plan.EffectStanzas.nodes) cfg.AddNode(Copy(stanza));', SRC)
        self.assertIn('WriteLegacyTransforms(w, null);', SRC)
        self.assertIn('WriteLegacyTransforms(w, t);', SRC)
        self.assertIn('PlanWeldSolarPanels(result, removeFunctionality, freezeSolar);', SRC)
        self.assertIn('PlanWeldControlSurfaces(result, removeFunctionality);', SRC)
if __name__ == '__main__': unittest.main()
