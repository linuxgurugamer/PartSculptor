"""Source integration contracts; actual KSP module behavior requires in-game tests."""
import unittest
from pathlib import Path
SRC = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
PLAN = SRC.split('static void PlanDuplicateEngineModules(', 1)[1].split('static void PlanWeldThrustProviderIndices(', 1)[0]
COPY = SRC.split('static ConfigNode CopyWeldEngineModule(', 1)[1].split('static List<WeldSource> PrepareWeld(', 1)[0]
PREP = SRC.split('static List<WeldSource> PrepareWeld(', 1)[1].split('static Vector3 WeldPoint(', 1)[0]
IDENTITY = SRC.split('static string WeldEngineConfigIdentity(', 1)[1].split('static bool TryWeldEngineHeat(', 1)[0]
HEAT = SRC.split('static bool TryWeldEngineHeat(', 1)[1].split('static bool TryWeldEngineThrust(', 1)[0]
class WeldIdenticalEnginesHeat0688(unittest.TestCase):
    def test_heat_accumulates_for_every_matching_copy(self):
        self.assertIn('first.Source.EngineHeatTotals.TryGetValue(first.Module, out previousHeat)', PLAN)
        self.assertIn('!TryWeldEngineHeat(first.Source, first.Module, out previousHeat)', PLAN)
        self.assertIn('first.Source.EngineHeatTotals[first.Module] = previousHeat + heat;', PLAN)
        self.assertIn('previousHeat + heat > float.MaxValue', PLAN)
        self.assertIn('copy.SetValue("heatProduction", Number(heat), true);', COPY)
        self.assertLess(PLAN.index('EngineHeatTotals[first.Module] ='), PLAN.index('source.DuplicateEngineModules.Add(module)'))
    def test_heat_omission_and_invalid_values(self):
        for token in ['module.GetValues("heatProduction")', 'values.Length == 1', 'heat >= 0 && heat <= float.MaxValue', 'configured.Length != live.Count', 'configured[i].GetValue("name") != live[i].moduleName', 'heat = live[index].heatProduction']:
            self.assertIn(token, HEAT)
    def test_identity_and_non_engine_parts(self):
        for token in ['part.partInfo.name', 'IsWeldEngine(m)', 'WeldSignature(module)', 'WeldEffectStanzas(config)', 'engine.maxThrust', 'engine.minThrust', 'engine.heatProduction', 'if (!modules.Any(IsWeldEngine) && live.Count == 0) return null;', 'if (current == null) continue;', 'StringComparison.Ordinal']:
            self.assertIn(token, IDENTITY)
    def test_mixed_selection_blocks_ui_and_both_export_paths(self):
        self.assertIn('weldEngineError = engineError;', SRC)
        self.assertIn('weldSelection.Count >= 2 && weldEngineError == null', SRC)
        self.assertIn('GUILayout.Label(weldEngineError, InvalidNameStyle(wrap))', SRC)
        self.assertIn('WeldEngineSelectionError(parts);', PREP)
        self.assertIn('if (engineError != null) throw new InvalidOperationException(engineError);', PREP)
        self.assertLess(PREP.index('ValidateWeldEngineConfigs(result);'), PREP.index('PlanWeldEngineTransforms(result'))
        self.assertIn('return WeldedText(PrepareWeld(anchor, parts, false, removeFunctionality, useOriginalConfig)', SRC)
        self.assertIn('List<WeldSource> sources = PrepareWeld(anchor, parts, true, removeFunctionality, useOriginalConfig);', SRC)
if __name__ == '__main__': unittest.main()
