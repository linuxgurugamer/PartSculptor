import re
import unittest
from weld_sources import ROOT, FILES, method

class WeldSupport740(unittest.TestCase):
    def test_recognition_delegates_to_rules(self):
        body = method(FILES['WeldDiagnostics'], 'static bool HasExplicitWeldSupport(')
        self.assertIn('return WeldRules.HasExplicitSupport(type);', body)
        self.assertNotIn('"Module', body)
        rules = (ROOT / 'Welding/WeldRules.cs').read_text()
        support = method(rules, 'static bool HasExplicitSupport(')
        for token in ('Find(name)', 'rule != null', 'WeldModuleAction.Retain', 'WeldModuleAction.Merge', 'WeldModuleAction.Convert', 'WeldModuleAction.Bake && !rule.UnconditionalBake'):
            self.assertIn(token, support)
        self.assertNotIn('rule.Warn', support)

    def test_default_supported_names(self):
        cfg = (ROOT.parent / 'GameData/PartSculptor/Rules.cfg').read_text()
        blocks = re.findall(r'WELD_RULES\s*\{([^{}]+)\}', re.sub(r'//.*', '', cfg))
        for name in 'ModuleEngines ModuleEnginesFX ModuleGimbal ModuleRCS ModuleRCSFX FXModuleAnimateRCS FXModuleAdnimateRCS ModuleAnimateGeneric ModuleLight ModuleCargoBay KerbalSeat ModuleWeldedControlSurface'.split():
            matches = [b for b in blocks if re.search(r'^\s*module = '+name+r'\s*$', b, re.M)]
            self.assertEqual(len(matches), 1, name)
            self.assertIn('action = Retain', matches[0])
            self.assertIn('warn = true', matches[0])

    def test_warning_policy(self):
        body = method(FILES['WeldDiagnostics'], 'static bool IsWeldWarningMetadata(')
        self.assertIn('!WeldRules.Warn(type)', body)
        self.assertNotIn('"Module', body)
        self.assertIn('else if (!HasExplicitWeldSupport(type))', FILES['WeldDiagnostics'])
        self.assertIn('No explicit welding support:', FILES['WeldDiagnostics'])
