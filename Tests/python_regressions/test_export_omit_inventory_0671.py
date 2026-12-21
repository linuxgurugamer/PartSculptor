"""Source contracts for mandatory inventory/cargo omission. In-game tests are separate."""
import unittest
from pathlib import Path
R = Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE, PART_EXPORT_POLICY
E = EXPORT_SOURCE
G = (R / 'PartSculptor/ProceduralPartGenerator.cs').read_text()

class OmitInventory0671(unittest.TestCase):
    def test_shared_exclusion_applies_to_config_and_live_modules(self):
        passive = PART_EXPORT_POLICY.split('HashSet<string> Passive', 1)[1].split('};', 1)[0]
        omitted = PART_EXPORT_POLICY.split('HashSet<string> AlwaysOmit', 1)[1].split('};', 1)[0]
        for module in ('ModuleCargoPart', 'ModuleInventoryPart'):
            self.assertIn('"' + module + '"', omitted)
            self.assertNotIn(module, passive)
        self.assertIn('.Concat(AlwaysOmit), StringComparer.Ordinal)', PART_EXPORT_POLICY)
        plan = E.split('internal static ExportPlan CreatePlan(', 1)[1].split('static void AddChoice(', 1)[0]
        self.assertLess(plan.index('if (PartExportPolicy.IsBaked(type)) continue;'), plan.index('AddChoice(plan, ordinals, type, original, null, null)'))
        self.assertIn('!PartExportPolicy.IsBaked(m.moduleName)', plan)
        self.assertIn('!IsExcludedExportModule(child)', plan)
        retained = E.split('static HashSet<PartModule> RetainedWeldModules(', 1)[1].split('static IEnumerable<ConfigNode> WeldConfigModules', 1)[0]
        self.assertIn('if (IsIgnoredWeldModule(config) || IsBakedWeldModule(p, config)) continue;', retained)
        self.assertIn('type != "Welded" && !IsWeldManagedSource(type)', E)
        self.assertIn('if (IsWeldVisualSwitcher(module) || IsWeldCompoundModule(type)) return true;', E)

    def test_all_generated_config_builders_filter_before_classification(self):
        for start, end in [('internal static string BuildGeneratedConfigText(', 'internal static string ExportGenerated('),
                           ('static ConfigNode BuildConfig(', 'static void AddNode('),
                           ('static ConfigNode BuildWeldedConfig(', 'static bool IsWeldRisk(')]:
            body = E.split(start, 1)[1].split(end, 1)[0]
            cleanup = 'RemoveWeldManagedModules(cfg);' if 'BuildWeldedConfig' in start else 'RemoveExcludedExportModules(cfg);'
            self.assertLess(body.index(cleanup), body.index('AddExportOrganizer(cfg);'))
        self.assertIn('RemoveExcludedExportModules(part);\n            AddExportOrganizer(part);', E)

    def test_manual_edits_remove_all_plain_and_conditional_instances(self):
        body = E.split('static bool IsExcludedExportModule(', 1)[1].split('static string EnsureExportOrganizer(', 1)[0]
        self.assertIn('node.name == "MODULE" || node.name.StartsWith("MODULE:", StringComparison.Ordinal)', body)
        self.assertIn('node.GetValues("name").Any(PartExportPolicy.ShouldOmit)', body)
        self.assertIn('Where(IsExcludedExportModule).ToArray()', body)
        self.assertIn('foreach (ConfigNode module in excluded) cfg.RemoveNode(module);', body)
        self.assertIn('if (!RemoveExcludedExportModules(cfg)) return text;', body)
        self.assertIn('editedConfig = MorphedPartExporter.StripExcludedExportModules(previewText);', E)
        self.assertIn('if (!session.RemoveFunctionality', E)
        self.assertIn('draft = MorphedPartExporter.StripExcludedExportModules(draft); savedConfig = draft;', G)
        localization = (R / 'PartSculptor/Export/PartExportLocalization.cs').read_text()
        self.assertIn('bool modulesRemoved = removeExcludedModules(cfg);', localization)
        self.assertIn('if (!modulesRemoved && !tagsChanged && previous ==', localization)
        self.assertIn('PartExportPolicy.IsBaked(type) && !PartExportPolicy.ShouldOmit(type)', (R / 'PartSculptor/Export/Morphed/MorphedPartValidator.cs').read_text())
        self.assertEqual(E.count('configText = EnsureExportOrganizer(configText);'), 1)
        self.assertIn('PartExportLocalization.EnsureExportOrganizer(edited, RemoveWeldManagedModules)', E)
        self.assertIn('SaveGeneratedAssets(primitive,name,EnsureExportOrganizer(cfg),parent,', E)
