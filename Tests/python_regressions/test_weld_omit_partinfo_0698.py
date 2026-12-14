"""Source contracts for weld-only omission of PartInfo metadata."""
import unittest
from pathlib import Path
E = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()

class WeldOmitPartInfo(unittest.TestCase):
    def test_exact_weld_only_name(self):
        body = E.split('static bool IsWeldPartInfo(',1)[1].split('static bool RemoveWeldPartInfoModules(',1)[0]
        self.assertIn('return type == "ModulePartInfo";', body)
        self.assertNotIn('StartsWith', body)
        omit = E.split('HashSet<string> AlwaysOmit',1)[1].split('};',1)[0]
        self.assertNotIn('ModulePartInfo', omit)
    def test_retention_and_index_planning(self):
        baked = E.split('static bool IsBakedWeldModule(',1)[1].split('static IEnumerable<ConfigNode> WeldConfigModules(',1)[0]
        self.assertIn('if (IsWeldPartInfo(type)) return true;', baked)
        retain = E.split('static bool RetainWeldConfigModule(',1)[1].split('static void RemapWeldThrustProviderIndex(',1)[0]
        self.assertIn('!IsBakedWeldModule(source.Part, module)', retain)
        indices = E.split('static void PlanWeldThrustProviderIndices(',1)[1].split('static bool RetainWeldConfigModule(',1)[0]
        self.assertIn('if (!RetainWeldConfigModule(source, module)) continue;', indices)
    def test_all_plain_and_conditional_nodes(self):
        body = E.split('static bool RemoveWeldPartInfoModules(',1)[1].split('internal static string StripWeldPartInfoModules(',1)[0]
        self.assertIn('WeldConfigModules(cfg)', body)
        self.assertIn('.Where(m => m.GetValues("name").Any(IsWeldPartInfo)).ToArray()', body)
        self.assertIn('foreach (ConfigNode module in omitted) cfg.RemoveNode(module);', body)
        nodes = E.split('static IEnumerable<ConfigNode> WeldConfigModules(',1)[1].split('static bool IsWeldPartInfo(',1)[0]
        self.assertIn('n.name == "MODULE" || n.name.StartsWith("MODULE:", StringComparison.Ordinal)', nodes)
    def test_preview_and_final_cleanup(self):
        self.assertIn('if (welding) previewText = MorphedPartExporter.StripWeldPartInfoModules(previewText);', E)
        build = E.split('static ConfigNode BuildWeldedConfig(',1)[1].split('static bool IsWeldRisk(',1)[0]
        self.assertIn('RemoveWeldPartInfoModules(cfg);', build)
        report = E.split('static string AddWeldReport(',1)[1].split('static string WeldedText(',1)[0]
        self.assertIn('if (RemoveWeldPartInfoModules(cfg))', report)
    def test_warning_exclusion(self):
        self.assertIn('!IsWeldWarningMetadata(m.moduleName) && !retained.Contains(m)', E)
        self.assertIn('!Baked.Contains(type) && !IsWeldPartInfo(type) && !IsWeldCompoundModule(type)', E)

if __name__ == '__main__': unittest.main()
