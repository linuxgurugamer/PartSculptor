"""Source contracts for mandatory inventory/cargo omission. In-game tests are separate."""
import unittest
from pathlib import Path
R = Path(__file__).resolve().parents[2]
E = (R / 'PartSculptor/MorphedPartExporter.cs').read_text()
G = (R / 'PartSculptor/ProceduralPartGenerator.cs').read_text()

class OmitInventory0671(unittest.TestCase):
    def test_shared_exclusion_applies_to_config_and_live_modules(self):
        passive = E.split('HashSet<string> Passive', 1)[1].split('};', 1)[0]
        omitted = E.split('HashSet<string> AlwaysOmit', 1)[1].split('};', 1)[0]
        for module in ('ModuleCargoPart', 'ModuleInventoryPart'):
            self.assertIn('"' + module + '"', omitted)
            self.assertNotIn(module, passive)
        self.assertIn('.Concat(AlwaysOmit), StringComparer.Ordinal)', E)
        plan = E.split('internal static ExportPlan CreatePlan(', 1)[1].split('static void AddChoice(', 1)[0]
        self.assertLess(plan.index('if (Baked.Contains(type)) continue;'), plan.index('if (useOriginalConfig)'))
        self.assertIn('!Baked.Contains(m.moduleName)', plan)
        self.assertIn('!IsExcludedExportModule(child)', plan)
        retained = E.split('static HashSet<PartModule> RetainedWeldModules(', 1)[1].split('static IEnumerable<ConfigNode> WeldConfigModules', 1)[0]
        self.assertIn('if (IsBakedWeldModule(p, config) || type == "Welded") continue;', retained)
        self.assertIn('type != "Welded" && !Baked.Contains(type)', E)
        self.assertIn('if (Baked.Contains(type) || IsWeldVisualSwitcher(module) || IsWeldCompoundModule(type)) return true;', E)

    def test_all_generated_config_builders_filter_before_classification(self):
        for start, end in [('internal static string BuildGeneratedConfigText(', 'internal static string ExportGenerated('),
                           ('static ConfigNode BuildConfig(', 'static void AddNode('),
                           ('static ConfigNode BuildWeldedConfig(', 'static bool IsWeldRisk(')]:
            body = E.split(start, 1)[1].split(end, 1)[0]
            self.assertLess(body.index('RemoveExcludedExportModules(cfg);'), body.index('AddExportOrganizer(cfg);'))
        self.assertIn('RemoveExcludedExportModules(part);\n            AddExportOrganizer(part);', E)

    def test_manual_edits_remove_all_plain_and_conditional_instances(self):
        body = E.split('static bool IsExcludedExportModule(', 1)[1].split('static string EnsureExportOrganizer(', 1)[0]
        self.assertIn('node.name == "MODULE" || node.name.StartsWith("MODULE:", StringComparison.Ordinal)', body)
        self.assertIn('node.GetValues("name").Any(AlwaysOmit.Contains)', body)
        self.assertIn('Where(IsExcludedExportModule).ToArray()', body)
        self.assertIn('foreach (ConfigNode module in excluded) cfg.RemoveNode(module);', body)
        self.assertIn('if (!RemoveExcludedExportModules(cfg)) return text;', body)
        self.assertIn('previewText = MorphedPartExporter.StripExcludedExportModules(previewText);', E)
        self.assertIn('if (welding && !removeWeldFunctionality)', E)
        self.assertIn('draft=MorphedPartExporter.StripExcludedExportModules(draft);savedConfig=draft;', G)
        self.assertIn('bool modulesRemoved = RemoveExcludedExportModules(cfg);', E)
        self.assertIn('if (!modulesRemoved && !tagsChanged && previous ==', E)
        self.assertIn('Baked.Contains(type) && !AlwaysOmit.Contains(type)', E)
        self.assertEqual(E.count('configText = EnsureExportOrganizer(configText);'), 2)
        self.assertIn('SaveGeneratedAssets(primitive,name,EnsureExportOrganizer(cfg),parent,', E)
