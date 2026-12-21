import unittest
from weld_sources import ROOT, FILES

class DrillFuelHandlers(unittest.TestCase):
    def test_rules(self):
        cfg = (ROOT.parent / 'GameData/PartSculptor/Rules.cfg').read_text()
        rules = (ROOT / 'Welding/WeldRules.cs').read_text()
        for name, handler in [('ModuleResourceHarvester','Drill'), ('ModuleAsteroidDrill','Drill'), ('ModuleCometDrill','Drill'), ('FSfuelSwitch','FuelSwitch'), ('InterstellarFuelSwitch','FuelSwitch'), ('ModuleB9PartSwitch','B9PartSwitch')]:
            action = 'Bake' if handler == 'B9PartSwitch' else 'Retain'
            self.assertRegex(cfg, r'module = '+name+r'\s+action = '+action+r'\s+handler = '+handler+r'\s+warn = true')
            self.assertIn('Is'+handler+'(string name) => Find(name)?.Handler == "'+handler+'"', rules)
        for handler in ['Drill','FuelSwitch']:
            self.assertIn('"'+handler+'"', (ROOT / 'Welding/WeldHandlerRegistry.cs').read_text())
    def test_drill_impact(self):
        self.assertIn('WeldRules.IsDrill(m.GetValue("name")) &&\n                !string.IsNullOrEmpty(m.GetValue("ImpactTransform"))', FILES['WeldAnimationProcessor'])
    def test_fuel_processing(self):
        src = FILES['WeldResourceProcessor']
        self.assertIn('if (WeldRules.IsFuelSwitch(type))', src)
        self.assertIn('if (!WeldRules.IsB9PartSwitch(type)) continue;', src)
        self.assertIn('WeldRules.IsB9PartSwitch(m.GetValue("name")) || WeldRules.IsFuelSwitch(m.GetValue("name"))', src)
    def test_b9_validation_and_state(self):
        self.assertIn('WeldRules.IsB9PartSwitch(module.GetValue("name"))', (ROOT/'Welding/WeldPlanValidator.cs').read_text())
        self.assertIn('WeldRules.IsB9PartSwitch(module.moduleName)', (ROOT/'Welding/WeldLiveState.cs').read_text())
        self.assertIn('!WeldRules.IsB9PartSwitch(type)', FILES['WeldModuleProcessor'])
