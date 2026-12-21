import unittest
from weld_sources import ROOT, FILES

class AnimationHandlers(unittest.TestCase):
    def test_assignments_and_parser(self):
        cfg = (ROOT.parent / 'GameData/PartSculptor/Rules.cfg').read_text()
        rules = (ROOT / 'Welding/WeldRules.cs').read_text()
        for name, handler in [('ModuleAnimateGeneric','Animation'), ('ModuleAnimationGroup','AnimationGroup'), ('ModuleDockingNode','Docking'), ('ModuleLight','Light'), ('ModuleCargoBay','CargoBay'), ('KerbalSeat','Seat')]:
            self.assertRegex(cfg, r'module = '+name+r'\s+action = Retain\s+handler = '+handler+r'\s+warn = true')
            self.assertIn('"'+handler+'"', (ROOT / 'Welding/WeldHandlerRegistry.cs').read_text())
            self.assertIn('Is'+handler+'(string name) => Find(name)?.Handler == "'+handler+'"', rules)
    def test_dispatch(self):
        for handler in ['Animation','AnimationGroup','Docking','Light','CargoBay']:
            self.assertIn('WeldRules.Is'+handler+'(module.GetValue("name"))', FILES['WeldAnimationProcessor'])
        self.assertIn('Any(WeldRules.IsSeat)', FILES['WeldTransformMapper'])
        self.assertIn('WeldRules.IsSeat(m.moduleName)', FILES['WeldTransformMapper'])
        self.assertIn('WeldRules.IsSeat(m.ModuleName)', (ROOT/'Welding/WeldPlanBuilder.cs').read_text())
    def test_required_bindings(self):
        validator = (ROOT/'Welding/WeldPlanValidator.cs').read_text()
        self.assertIn('WeldRules.IsSeat(name)) yield return "seatPivotName"', validator)
        self.assertIn('WeldRules.IsDocking(name)) yield return "nodeTransformName"', validator)
