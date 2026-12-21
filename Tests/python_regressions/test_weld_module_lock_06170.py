"""Source-level contracts for whole-part module locks; KSP runtime testing is separate."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
B = (ROOT / 'PartSculptor/PartSculptorWhiteBlacklist.cs').read_text()
from weld_sources import EXPORT_SOURCE
E = EXPORT_SOURCE
class WeldModuleLockTests(unittest.TestCase):
    def test_default_exclude_rules(self):
        import re
        game = ROOT / 'GameData/PartSculptor'
        cfg = (game / 'Rules.cfg').read_text()
        names = re.findall(r'module = (\w+)\s+action = Exclude', cfg)
        self.assertCountEqual(names, ['ProceduralPart', 'WingProcedural', 'SmartTankPart',
                                     'DiameterMatcher', 'ModuleCarnationVariablePart', 'ModuleRobotArmScanner', 'BaseServo', 'MuMechToggle', 'MuMechServo', 'WingManipulator', 'ModulePartSculptorDoor'])
        self.assertNotIn('excludePartsWithModule', (game / 'Rules.cfg').read_text())
        self.assertNotIn('excludePartsWithModule', B)
        self.assertNotIn('weldingLockedModules', B)

    def test_live_inherited_and_config_modules(self):
        rules = (ROOT / 'PartSculptor/Welding/WeldRules.cs').read_text()
        self.assertIn('exclusions = allRules.Where(r => r.Action == WeldModuleAction.Exclude).ToArray()', rules)
        match = rules.split('static string MatchPart(Part part, WeldRule[] candidates, out WeldRule matched)', 1)[1].split('internal static WeldRule Find(', 1)[0]
        for token in ('candidate.Modules', 'module.moduleName', 'module.GetType()', 'MatchModule(candidates, name, module.GetType())',
                      'info.partConfig', 'node.GetValues("name")', 'MatchModule(candidates, name)'):
            self.assertIn(token, match)
        self.assertNotIn('isEnabled', match)
        self.assertNotIn('IgnoreModule(', match)

    def test_exclude_before_connectivity(self):
        self.assertIn('WeldRules.ExcludedModule(part)', (ROOT / 'PartSculptor/PartSculptor.cs').read_text())
        self.assertIn('WeldRules.ExcludedModule(p)', E)
        builder = (ROOT / 'PartSculptor/Welding/WeldPlanBuilder.cs').read_text()
        selection = builder.split('static WeldSelection ResolveSelection(', 1)[1].split('static void ResolvePartSelection(', 1)[0]
        self.assertLess(selection.index('Exporter.WeldExclusionReason'), selection.index('Exporter.ConnectedWeldParts'))
        self.assertIn('result.Excluded[part] = reason', selection)

    def test_common_guard_and_weld_only(self):
        self.assertIn('if (key == "lockWelding") return WeldingLockReason(part) != null;', B)
        self.assertIn('return PartNameLocked(part, key);', B)
        reason = E.split('internal static string WeldExclusionReason(', 1)[1].split('internal static HashSet<Part> ConnectedWeldParts(', 1)[0]
        self.assertIn('PartSculptorWhiteBlacklist.WeldingLockReason(p)', reason)
        self.assertLess(reason.index('if (blacklistReason != null) return blacklistReason;'), reason.index('HasUnsupportedWeldSolar(p, freezeSolar)'))
        self.assertNotIn('WeldModuleExclusion(', reason)
        self.assertIn('WeldExclusionReason(anchor)', E)
        self.assertIn('WeldExclusionReason(p, session.FreezeSolarPanels)', E)
        prep = E.split('static List<WeldSource> PrepareWeld(', 1)[1].split('string controlSurfaceError', 1)[0]
        self.assertIn('WeldExclusionReason(p, freezeSolar)', prep)
        self.assertIn('if (exclusion != null)', prep)
        self.assertIn('throw new InvalidOperationException("Cannot weld "', prep)
if __name__ == '__main__': unittest.main()
