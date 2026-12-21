import unittest
from weld_sources import ROOT

class CompatibilityLimits(unittest.TestCase):
    def test_configured_limit(self):
        rules = (ROOT / "Welding/WeldRules.cs").read_text()
        helper = rules.split("internal static string ControlSurfaceLimitError(int count)", 1)[1].split("internal static void ValidateLimits", 1)[0]
        for token in ("r.Maximum.HasValue", "controlSurfaceRules.FirstOrDefault", "count > r.Maximum.Value", "rule == null ? null : LimitMessage(rule, count)"):
            self.assertIn(token, helper)
        self.assertIn('LimitName(rule.Module) == LimitName(outputName)', rules)
    def test_no_duplicate_numeric_limit(self):
        for path in (ROOT / "Welding").rglob("*.cs"):
            self.assertNotIn("WeldControlSurfaceError", path.read_text())
            self.assertNotIn("ValidateWeldControlSurfaceConfig", path.read_text())
    def test_default(self):
        cfg = (ROOT.parent / "GameData/PartSculptor/Rules.cfg").read_text()
        self.assertRegex(cfg, r"module = ModuleControlSurface\s+action = Convert\s+handler = ControlSurface\s+maximum = 1")
