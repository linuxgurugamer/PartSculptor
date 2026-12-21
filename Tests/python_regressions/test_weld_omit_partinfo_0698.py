"""Source contracts for weld-only omission of PartInfo metadata."""
import unittest
from pathlib import Path
from weld_sources import ROOT, EXPORT_SOURCE, PART_EXPORT_POLICY
E = EXPORT_SOURCE

class WeldOmitPartInfo(unittest.TestCase):
    def test_exact_weld_only_name(self):
        cfg = (ROOT.parent / 'GameData/PartSculptor/Rules.cfg').read_text()
        self.assertRegex(cfg, r'module = ModulePartInfo\s+mandatory = true\s+action = Remove\s+warn = false')
        self.assertNotIn('IsWeldPartInfo(', E)
        omit = PART_EXPORT_POLICY.split('HashSet<string> AlwaysOmit',1)[1].split('};',1)[0]
        self.assertNotIn('ModulePartInfo', omit)
    def test_retention_and_index_planning(self):
        baked = E.split('static bool IsBakedWeldModule(',1)[1].split('static IEnumerable<ConfigNode> WeldConfigModules(',1)[0]
        self.assertNotIn('"ModulePartInfo"', baked)
        retain = E.split('static bool RetainWeldConfigModule(',1)[1].split('static void RemapWeldThrustProviderIndex(',1)[0]
        self.assertIn('!IsIgnoredWeldModule(module)', retain)
        indices = E.split('static void PlanWeldThrustProviderIndices(',1)[1].split('static bool RetainWeldConfigModule(',1)[0]
        self.assertIn('if (!RetainWeldConfigModule(source, module)) continue;', indices)
    def test_all_plain_and_conditional_nodes(self):
        body = E.split('static bool RemoveWeldManagedModules(',1)[1].split('internal static string StripWeldPreviewModules(',1)[0]
        self.assertIn('WeldConfigModules(cfg)', body)
        self.assertIn('.Where(IsWeldManagedModule).ToArray()', body)
        self.assertIn('foreach (var original in originals) cfg.RemoveNode(original);', body)
        nodes = E.split('static IEnumerable<ConfigNode> WeldConfigModules(',1)[1].split('internal static bool IsIgnoredWeldModule(',1)[0]
        self.assertIn('n.name == "MODULE" || n.name.StartsWith("MODULE:", StringComparison.Ordinal)', nodes)
    def test_preview_and_final_cleanup(self):
        self.assertIn('previewText = WeldedPartExporter.StripWeldPreviewModules(previewText);', E)
        build = E.split('static ConfigNode BuildWeldedConfig(',1)[1].split('static bool IsWeldRisk(',1)[0]
        self.assertIn('RemoveWeldManagedModules(cfg);', build)
        report = E.split('static string AddWeldReport(',1)[1].split('static string WeldedText(',1)[0]
        self.assertIn('m.GetValues("name").Any(WeldRules.StripFromPreview)', report)
    def test_warning_exclusion(self):
        self.assertIn('!IsWeldWarningMetadata(m.moduleName) && !retained.Contains(m)', E)
        self.assertIn('!IsWeldManagedSource(type) && !IsWeldCompoundModule(type)', E)

if __name__ == '__main__': unittest.main()
