import unittest
from weld_sources import ROOT, FILES

class WarningPolicy(unittest.TestCase):
    def test_common_gate(self):
        rules = (ROOT / "Welding/WeldRules.cs").read_text()
        self.assertIn("Warn(name) && !PartSculptorWhiteBlacklist.IgnoreModule(name)", rules)
        self.assertIn("WarnNotice(name) && !HasExplicitSupport(name)", rules)
        self.assertIn("WeldSettings.WarnFilteredModules && FilterSource(name) && Warn(name)", rules)
        self.assertIn("!PartSculptorWhiteBlacklist.LegacyIgnoredModule(name) && !IsGlowStrip(name)", rules)
    def test_diagnostics(self):
        src = FILES["WeldDiagnostics"]
        for gate in ("WarnModule", "WarnUnmapped", "WarnUnsupported", "WarnFilteredModule"):
            self.assertIn("WeldRules." + gate + "(", src)
        self.assertNotIn('type != "Welded"', src[src.index("static bool IsWeldRisk"):src.index("static bool IsWeldJettison")])
    def test_fallback_notice_only(self):
        src = (ROOT / "Welding/WeldPlanBuilder.cs").read_text()
        self.assertIn("if (WeldRules.WarnNotice(controller.ModuleName))", src)
        self.assertLess(src.index('controller.OutputConfig = null;', src.index('controller.Reason = "RCS animation has no exportable curves."')), src.index('if (WeldRules.WarnNotice(controller.ModuleName))'))
