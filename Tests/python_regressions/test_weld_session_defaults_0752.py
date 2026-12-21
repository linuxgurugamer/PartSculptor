"""Source integration contracts for defaults; KSP scenarios in Tests/WeldHandlers.md."""
import re
import unittest
from weld_sources import ROOT, FILES, method

SETTINGS = (ROOT / 'Welding/WeldSettings.cs').read_text()
SESSION = (ROOT / 'Welding/WeldSession.cs').read_text()
WINDOW = FILES['WeldWindow']
STATE = FILES['WeldSession']
SELECTOR = FILES['WeldPartSelector']
BUILDER = (ROOT / 'Welding/WeldPlanBuilder.cs').read_text()
REPORT = (ROOT / 'Welding/WeldPlanReport.cs').read_text()
CFG = (ROOT.parent / 'GameData/PartSculptor/WeldSettings.cfg').read_text()
CHOICES = {
    'defaultConfigSource': ('Original', 'Patched'),
    'defaultDestination': ('Catalog', 'Subassembly'),
    'defaultFunctionality': ('Retain', 'RemoveKeepCrew', 'Static'),
    'defaultInventory': ('Rule', 'Largest', 'Merge'),
    'defaultSeparators': ('Ask', 'Include', 'Exclude'),
    'defaultCompoundParts': ('Ask', 'Include', 'Exclude'),
}
BOOLEANS = {
    'defaultFreezeSolarPanels': 'false', 'defaultOmitInterior': 'false',
    'defaultReportSources': 'true', 'defaultReportWarnings': 'true', 'defaultReportComments': 'true',
    'defaultLogDetails': 'false', 'defaultLogRcs': 'false', 'defaultLogAnimations': 'false',
    'defaultLogSolar': 'false', 'defaultLogColliders': 'false',
}

class SessionDefaults752(unittest.TestCase):
    def test_shipped_defaults_and_reader(self):
        for key, choices in CHOICES.items():
            self.assertRegex(CFG, rf'(?m)^\s*{key} = {choices[0]}$')
            allowed = ', '.join(f'"{c}"' for c in choices)
            self.assertIn(f'{key} = ReadChoice(node, "{key}", {key}, {allowed});', SETTINGS)
            self.assertIn(f'{key} = "{choices[0]}"', SETTINGS)
        for key, default in BOOLEANS.items():
            self.assertRegex(CFG, rf'(?m)^\s*{key} = {default}$')
            self.assertIn(f'{key} = ReadBool(node, "{key}", {key});', SETTINGS)
            self.assertEqual(len(re.findall(r'^\s*'+key+r'\s*=', CFG, re.M)), 1)
        reader = method(SETTINGS, 'static string ReadChoice(')
        for token in ('if (!node.HasValue(key)) return previous;', 'node.GetValues(key).Length == 1',
                      'foreach (string choice in allowed)', 'StringComparison.OrdinalIgnoreCase',
                      'Invalid(key);', 'return previous;'):
            self.assertIn(token, reader)

    def test_independent_and_exclusive_options(self):
        apply = method(SETTINGS, 'internal static void ApplySessionDefaults(')
        for token in ('defaultConfigSource == "Original" && !requiresPatchedConfig',
                      'defaultDestination == "Subassembly"', 'defaultFunctionality != "Retain"',
                      'defaultFunctionality == "RemoveKeepCrew"', 'session.OmitInterior = defaultOmitInterior',
                      'defaultInventory == "Merge" ||', '(defaultInventory == "Rule" && WeldRules.MergeInventory)',
                      'session.IncludeSeparators = PartChoice(defaultSeparators)',
                      'session.IncludeCompoundParts = PartChoice(defaultCompoundParts)'):
            self.assertIn(token, apply)
        self.assertIn('choice == "Ask" ? (bool?)null : choice == "Include"', SETTINGS)

    def test_open_and_reset_share_profile(self):
        self.assertIn('WeldSettings.ApplySessionDefaults(this, requiresPatchedConfig)', SESSION)
        opening = method(WINDOW, 'internal static void OpenWeld(')
        self.assertLess(opening.index('session.ApplyDefaults();'), opening.index('session.SelectedParts.Add(anchor)'))
        reset = method(STATE, 'static void ResetSettings()')
        for token in ('session.ApplyDefaults(weldRequiresPatchedConfig)', 'session.IgnoredModules.Clear()',
                      'session.IgnoredInstances.Clear()', 'session.FuelSwitchConfig =', 'ClearPreview()',
                      'WeldModuleIgnoreChanged()', 'RefreshWeldCache()'):
            self.assertIn(token, reset)
        self.assertNotIn('ApplyDefaults', method(STATE, 'static void ResetSettingsView()'))
        self.assertEqual(WINDOW.count('session.ApplyDefaults('), 1)
        self.assertEqual(STATE.count('session.ApplyDefaults('), 1)
        refresh = method(STATE, 'static void RefreshWeldConfigRequirement()')
        self.assertIn('WeldSettings.RequirePatchedConfigForReStock', refresh)
        self.assertIn('session.UseOriginalConfig = false', refresh)
        self.assertIn('RefreshWeldConfigRequirement();', SELECTOR)

    def test_solar_default_cannot_bypass_rule(self):
        self.assertIn('defaultFreezeSolarPanels && WeldRules.AllowSolarFreeze', SETTINGS)
        self.assertIn('session.FreezeSolarPanels = DefaultFreezeSolarPanels;', SETTINGS)
        self.assertIn('WeldExclusionReason(part, WeldSettings.DefaultFreezeSolarPanels)', WINDOW)
        self.assertIn('WeldExclusionReason(anchor, session.FreezeSolarPanels)', WINDOW)

    def test_advanced_reset_and_indicator(self):
        apply = method(SETTINGS, 'internal static void ApplyAdvancedDefaults(')
        match = method(SETTINGS, 'internal static bool MatchesAdvancedDefaults(')
        for key in BOOLEANS:
            if key.startswith(('defaultReport', 'defaultLog')):
                field = key[len('default'):]
                self.assertIn(f'session.{field} = {key};', apply)
                self.assertIn(f'session.{field} == {key}', match)
        self.assertIn('WeldSettings.ApplyAdvancedDefaults(session)', STATE)
        self.assertIn('WeldSettings.MatchesAdvancedDefaults(session) ? "Defaults" : "Custom"', WINDOW)

    def test_effective_choices_reported_from_plan(self):
        for field in ('UseOriginalConfig', 'KeepIVAAndCrew', 'OmitInterior', 'FreezeSolarPanels',
                      'SumInventories', 'IncludeSeparators', 'IncludeCompoundParts'):
            self.assertIn(f'{field} = session.{field}', BUILDER)
            self.assertIn(f'plan.{field}', REPORT)
        self.assertIn('WeldSettings.MinimumParts', SELECTOR)
        self.assertIn('WeldSettings.MinimumParts', WINDOW)

    def test_audit_is_shipped(self):
        audit = ROOT.parent / 'Docs/WeldPolicyAudit.md'
        self.assertEqual(audit.read_bytes(), (ROOT.parent / 'GameData/PartSculptor/Docs/WeldPolicyAudit.md').read_bytes())
        for section in ('Remaining hardcoded policy or behavior', 'Necessary implementation-specific restrictions'):
            self.assertIn(section, audit.read_text())

if __name__ == '__main__':
    unittest.main()
