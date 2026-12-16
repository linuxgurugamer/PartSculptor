"""Source contracts for duplicate engine-part module consolidation; runtime KSP test separately."""
import unittest
from pathlib import Path
SRC = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
PLAN = SRC.split('static void PlanDuplicateEngineModules(', 1)[1].split('static ConfigNode CopyWeldEngineModule(', 1)[0]
COPY = SRC.split('static ConfigNode CopyWeldEngineModule(', 1)[1].split('static List<WeldSource> PrepareWeld(', 1)[0]
PREP = SRC.split('static List<WeldSource> PrepareWeld(', 1)[1].split('static Vector3 WeldPoint(', 1)[0]
CFG = SRC.split('static ConfigNode BuildWeldedConfig(', 1)[1].split('const string WeldCommentBegin', 1)[0]
REPORT = SRC.split('static string WeldReport(', 1)[1].split('static string AddWeldReport(', 1)[0]

class DuplicateEngines0674(unittest.TestCase):
    def test_exact_definition_and_source_type_and_per_source_ordinal(self):
        self.assertIn('return type == "ModuleEngines" || type == "ModuleEnginesFX";', SRC)
        self.assertIn('if (!modules.Any(IsWeldEngine)) continue;', PLAN)
        self.assertIn('WriteConfigNode(signature, module, 0);', PLAN)
        self.assertIn('source.Part.partInfo.name + "\\n" + signature.ToString()', PLAN)
        self.assertIn('var occurrences = new Dictionary<string, int>', PLAN)
        self.assertIn('occurrences[key] = ordinal + 1;', PLAN)
        self.assertIn('if (ordinal == matches.Count)', PLAN)
        self.assertIn('matches[ordinal]', PLAN)
        self.assertIn('source.DuplicateEngineModules.Add(module);', PLAN)
        self.assertIn('first.Source.EngineModuleCopies[first.Module] = copies;', PLAN)

    def test_only_valid_engine_thrust_is_consolidated(self):
        self.assertIn('TryWeldEngineThrust(module, "maxThrust", out maxThrust)', PLAN)
        self.assertIn('TryWeldEngineThrust(module, "minThrust", out minThrust)', PLAN)
        self.assertIn('maxThrust * copies > float.MaxValue', PLAN)
        self.assertIn('thrust >= 0 && thrust <= float.MaxValue', SRC)
        self.assertIn('Copy(merged) : Copy(module);', COPY)
        self.assertIn('if (IsWeldEngine(module))', COPY)
        self.assertIn('new[] { "maxThrust", "minThrust" }', COPY)
        self.assertIn('copy.SetValue(field, Number(thrust * copies), true);', COPY)
        self.assertNotIn('module.SetValue(', COPY)

    def test_plan_precedes_modifier_accounting_and_export_uses_plan(self):
        self.assertLess(PREP.index('PlanDuplicateEngineModules(result, removeFunctionality);'), PREP.index('RetainedWeldModules(p, removeFunctionality, source.Config, omitted, source.InstanceIgnores)'))
        self.assertIn('m.moduleName == type && matched.Add(m)', SRC)
        self.assertIn('!duplicateEngineModules.Contains(config)) retained.Add(m);', SRC)
        self.assertIn('RetainWeldConfigModule(source, module)', CFG)
        self.assertIn('!source.DuplicateEngineModules.Contains(module)', SRC)
        self.assertIn('cfg.AddNode(CopyWeldEngineModule(source, module));', CFG)
        self.assertIn('if (removeFunctionality) return;', PLAN)
        self.assertIn('IsWeldJettison(module)', PLAN)

    def test_report_and_preview_export_share_plan(self):
        self.assertIn('duplicate engine-part module definition(s) removed', REPORT)
        self.assertIn('configured thrust summed.', REPORT)
        self.assertIn('other module parameters retained once.', REPORT)
        self.assertIn('return WeldedText(PrepareWeld(anchor, parts, false, removeFunctionality, useOriginalConfig)', SRC)
        self.assertIn('List<WeldSource> sources = PrepareWeld(anchor, parts, true, removeFunctionality, useOriginalConfig);', SRC)
        self.assertIn('configText = AddWeldReport(configText, sources, removeFunctionality);', SRC)

if __name__ == '__main__': unittest.main()
