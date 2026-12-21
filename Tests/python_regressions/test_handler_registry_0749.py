import re
import unittest
from weld_sources import ROOT, method

REG = (ROOT/'Welding/WeldHandlerRegistry.cs').read_text()
RULES = (ROOT/'Welding/WeldRules.cs').read_text()

class HandlerRegistry749(unittest.TestCase):
    def test_all_shipped_handlers_registered(self):
        names = set(re.findall(r'add\("(\w+)"', REG))
        names.update(re.findall(r'AddMerge\(result, "(\w+)"', REG))
        for group in re.findall(r'foreach \(string name in new\[\] \{([^}]+)\}', REG):
            names.update(re.findall(r'"(\w+)"', group))
        cfg = (ROOT.parent/'GameData/PartSculptor/Rules.cfg').read_text()
        self.assertEqual(names, set(re.findall(r'^\s*handler = (\w+)\s*$', cfg, re.M)))
        self.assertEqual(len(names), 35)

    def test_registry_owns_validation(self):
        parse = method(RULES, 'static WeldRule Parse(')
        self.assertIn('WeldHandlerRegistry.Resolve(rule, handler)', parse)
        self.assertNotIn('handler.Equals(', parse)
        self.assertIn('StringComparer.OrdinalIgnoreCase', REG)
        self.assertIn('!handlers.TryGetValue(requested, out registration) || !registration.Accepts(rule)', REG)
        self.assertIn('rule.Handler = registration.Name', REG)
        self.assertIn('Welding\\WeldHandlerRegistry.cs', (ROOT/'PartSculptor.csproj').read_text())

    def test_selector_and_action_guards(self):
        for token in ('Retain(r) && Family(r)', 'Retain(r) && Exact(r)',
                      'Exact(r) && Bake(r)', 'Exact(rule) || rule.IsPartSelector',
                      'r.Module == moduleName, moduleName, merge, groupKey',
                      'r.Module == nameof(ModuleDeployableSolarPanel)',
                      'r.Module == WeldRules.InventoryModuleName',
                      'r.Module == "ModuleB9PartSwitch"'):
            self.assertIn(token, REG)

    def test_legacy_inference(self):
        for token in ('required = "ControlSurface"', 'required = "SolarPanel"',
                      'required = "Inventory"', 'required = capability.Name',
                      'rule.Action = WeldModuleAction.Convert;'):
            self.assertIn(token, REG)
