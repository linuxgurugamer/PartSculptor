"""Source contracts for additive module ignores and grouped warnings (not Unity runtime tests)."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE
E = EXPORT_SOURCE
B = (ROOT / 'PartSculptor/PartSculptorWhiteBlacklist.cs').read_text()
R = E.split('internal static string GetWeldModuleWarnings(', 1)[1].split('internal static string WeldRemoveLabel(', 1)[0]
class WeldIgnoreModules(unittest.TestCase):
    def test_additive_ignore_keys(self):
        self.assertIn('PartSculptorRuleConfig.Nodes("LOCKS")', B)
        self.assertIn('node.GetValues("ignoreModule")', B)
        self.assertIn('ignoredModules.Add(name)', B)
        self.assertIn('ignoredModules = new HashSet<string>(StringComparer.OrdinalIgnoreCase)', B)
        self.assertIn('ignoredModules.Contains((moduleName ?? "").Trim())', B)
        cfg = (ROOT / 'GameData/PartSculptor/Rules.cfg').read_text()
        self.assertEqual([line.strip() for line in cfg.splitlines() if line.startswith('PARTSCULPTOR')], ['PARTSCULPTOR'])
        self.assertEqual([line.strip().split(' = ')[1] for line in cfg.splitlines() if line.strip().startswith('ignoreModule = ')],
            [])
        rules = (ROOT / 'GameData/PartSculptor/Rules.cfg').read_text()
        for name in ('ModuleCargoPart', 'ModulePartInfoInPaw', 'ModuleDragModifier', 'ModuleTripLogger', 'ModulePartVariants'):
            self.assertIn('module = ' + name + '\n', rules)
    def test_group_by_part_and_reason(self):
        self.assertIn('new SortedDictionary<string, SortedSet<string>>', R)
        self.assertIn('title + " (" + part.partInfo.name', R)
        self.assertIn('string.Join(", ", pair.Value.ToArray())', R)
        for reason in ('Static snapshot:', 'Visual-only part:', 'Jettison disabled:', 'Current appearance baked:', 'Unsupported or baked module:', 'No explicit welding support:', 'Unmapped live module:'):
            self.assertIn(reason, R)
        self.assertIn('warnings[group] = count + 1', R)
        self.assertIn('modules.Add(type)', R)
    def test_no_ignored_module_warnings(self):
        self.assertIn('IsIgnoredWeldModule(module) || IsWeldWarningMetadata(type)', R)
        self.assertIn('IsWeldWarningMetadata(type)', R.split('foreach (PartModule module',1)[1])
        meta = E.split('static bool IsWeldWarningMetadata(',1)[1].split('static bool HasExplicitWeldSupport(',1)[0]
        self.assertIn('PartSculptorWhiteBlacklist.IgnoreModule(type)', meta)
        self.assertIn('!IsIgnoredWeldModule(m) && !IsBakedWeldModule(p, m)', E)
        self.assertIn('!PartSculptorWhiteBlacklist.IgnoreModule(m.moduleName)', E)
    def test_remove_before_planning_and_keep_original(self):
        body = E.split('source.Config = useOriginalConfig ? original.Config : p.partInfo.partConfig;',1)[1]
        self.assertLess(body.index('source.Config = Copy(source.InputConfig);'), body.index('ApplySourceInstanceIgnores(source, removeFunctionality);'))
        self.assertLess(body.index('ApplySourceInstanceIgnores(source, removeFunctionality)'), body.index('PlanWeldSolarPanels(result'))
        self.assertIn('if (IsIgnoredWeldModule(pair.Value) ||', E)
        self.assertIn('!IsIgnoredWeldModule(module)', E.split('static bool RetainWeldConfigModule(',1)[1].split('static void RemapWeldThrustProviderIndex',1)[0])
        self.assertIn('ValidateIgnoredWeldModules(previewText)', E)
        self.assertIn('ValidateIgnoredWeldModules(configText)', E)
if __name__ == '__main__': unittest.main()
