"""Source-level contracts for whole-part module locks; KSP runtime testing is separate."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
B = (ROOT / 'PartSculptor/PartSculptorWhiteBlacklist.cs').read_text()
E = (ROOT / 'PartSculptor/MorphedPartExporter.cs').read_text(encoding='utf-8-sig')
class WeldModuleLockTests(unittest.TestCase):
    def test_additive_default_and_separate_ignore(self):
        self.assertIn('GetConfigNodes("PARTSCULPTORWHITEBLACKLIST")', B)
        self.assertIn('node.GetValues("excludePartsWithModule")', B)
        self.assertIn('weldingLockedModules = new HashSet<string>(StringComparer.OrdinalIgnoreCase)', B)
        self.assertIn('if (name.Length != 0) weldingLockedModules.Add(name);', B)
        cfg = (ROOT / 'GameData/PartSculptor/PartSculptorBlacklist.cfg').read_text()
        self.assertIn('excludePartsWithModule = ProceduralPart', cfg)
        self.assertNotIn('ignoreModule = ProceduralPart', cfg)
        self.assertIn('excludePartsWithModule = WingProcedural', cfg)
        self.assertNotIn('ignoreModule = WingProcedural', cfg)
        self.assertIn('excludePartsWithModule = SmartTankPart', cfg)
        self.assertNotIn('ignoreModule = SmartTankPart', cfg)
        self.assertIn('excludePartsWithModule = DiameterMatcher', cfg)
        self.assertNotIn('ignoreModule = DiameterMatcher', cfg)
        self.assertIn('excludePartsWithModule = ModuleCarnationVariablePart', cfg)
        self.assertNotIn('ignoreModule = ModuleCarnationVariablePart', cfg)
    def test_live_inherited_and_config_modules(self):
        match = B.split('private static string WeldingLockedModule(', 1)[1].split('internal static string WeldingLockReason(', 1)[0]
        for token in ('part.Modules', 'module.moduleName', 'type.BaseType', 'weldingLockedModules.Contains(type.Name)', 'part.partInfo.partConfig', 'config.GetNodes("MODULE")', 'module.GetValues("name")', 'weldingLockedModules.Contains(name)'):
            self.assertIn(token, match)
        self.assertNotIn('isEnabled', match)
        self.assertNotIn('IgnoreModule(', match)
    def test_common_guard_and_weld_only(self):
        self.assertIn('if (key == "lockWelding") return WeldingLockReason(part) != null;', B)
        self.assertIn('return PartNameLocked(part, key);', B)
        reason = E.split('internal static string WeldExclusionReason(', 1)[1].split('internal static HashSet<Part> ConnectedWeldParts(', 1)[0]
        self.assertIn('PartSculptorWhiteBlacklist.WeldingLockReason(p)', reason)
        self.assertLess(reason.index('if (blacklistReason != null) return blacklistReason;'), reason.index('if (p.Modules != null)'))
        self.assertIn('WeldModuleExclusion(module.moduleName)', reason)
        self.assertIn('WeldExclusionReason(anchor)', E)
        self.assertIn('WeldExclusionReason(p, freezeWeldSolar)', E)
        prep = E.split('static List<WeldSource> PrepareWeld(', 1)[1].split('string controlSurfaceError', 1)[0]
        self.assertIn('WeldExclusionReason(p, freezeSolar)', prep)
        self.assertIn('if (exclusion != null)', prep)
        self.assertIn('throw new InvalidOperationException("Cannot weld "', prep)
if __name__ == '__main__': unittest.main()
