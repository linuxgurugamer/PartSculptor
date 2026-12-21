"""Check the shipped controller rules and their editor integration."""
from fnmatch import fnmatchcase
import re
import unittest
from weld_sources import ROOT

CFG = (ROOT.parent / 'GameData/PartSculptor/Rules.cfg').read_text()
RULES = [dict(re.findall(r'^\s*(\w+)\s*=\s*(\S+)', block, re.M))
         for block in re.findall(r'WELD_RULES\s*\{([^}]*)\}', CFG)]
WELD = ROOT / 'Welding'


class ControllerRules(unittest.TestCase):
    def test_controller_table(self):
        groups = {
            'Wheel': ['ModuleWheel*', 'KSPWheel*', 'KSPSWheelBrakes'],
            'Parachute': ['ModuleParachute', 'RealChuteModule', 'RealChuteFAR'],
            'Deployable': ['ModuleDeployable*', 'ModuleDeployablePart'],
            'SolarPanel': ['ModuleDeployableSolarPanel'],
            'Compound': ['CModuleStrut', 'CModuleLinkedMesh', 'CModuleFuelLine', 'CompoundPartModule'],
        }
        for handler, names in groups.items():
            for name in names:
                key = 'modulePattern' if '*' in name else 'module'
                if name == 'ModuleDeployablePart':
                    key = 'baseClass'
                matches = [r for r in RULES if r.get(key) == name]
                self.assertEqual(len(matches), 1, name)
                self.assertEqual(matches[0]['handler'], handler)
                self.assertEqual(matches[0]['action'], 'VisualOnly' if handler == 'Compound' else 'Retain')

    def test_overlap(self):
        source = (WELD / 'WeldRules.cs').read_text().split('static WeldRule Find(string name)', 1)[1]
        self.assertLess(source.index('rules.TryGetValue'), source.index('patterns.LastOrDefault'))

        def handler(name, bases=()):
            for rule in RULES:
                if rule.get('module') == name:
                    return rule.get('handler')
            for rule in reversed(RULES):
                if fnmatchcase(name, rule.get('modulePattern', '')) or rule.get('baseClass') in bases:
                    return rule.get('handler')

        base = ('ModuleDeployablePart',)
        self.assertEqual(handler('ModuleDeployableSolarPanel', base), 'SolarPanel')
        self.assertEqual(handler('CustomAntenna', base), 'Deployable')
        self.assertEqual(handler('ModuleDeployableAntenna'), 'Deployable')
        for name in ('ModuleWheelBase', 'KSPWheelMotor', 'KSPSWheelBrakes'):
            self.assertEqual(handler(name), 'Wheel')
        self.assertNotEqual(handler('ModuleReactionWheel'), 'Wheel')

    def test_editor_routes(self):
        validator = (WELD / 'Processing/WeldValidator.cs').read_text()
        self.assertNotIn('ModulePartSculptor.IsWheelModuleName', validator)
        self.assertIn('WeldRules.IsWheel', validator)
        self.assertIn('WeldRules.IsSolar', validator)
        self.assertIn('WeldRules.Find(type)?.Handler == "Parachute"', validator)
        self.assertIn('WeldRules.IsCompound(p)',
                      (WELD / 'UI/WeldPartSelector.cs').read_text())
