import re
import unittest
from weld_sources import ROOT, FILES

class PropulsionHandlers(unittest.TestCase):
    def test_default_assignments(self):
        cfg = (ROOT.parent / 'GameData/PartSculptor/Rules.cfg').read_text()
        for handler, names in [('Engine', ['ModuleEngines','ModuleEnginesFX']), ('Gimbal',['ModuleGimbal']), ('RCS',['ModuleRCS','ModuleRCSFX']), ('RCSAnimation',['FXModuleAnimateRCS','FXModuleAdnimateRCS'])]:
            for name in names:
                self.assertRegex(cfg, r'module = '+name+r'\s+action = Retain\s+handler = '+handler+r'\s+warn = true')
    def test_parser_and_lookup(self):
        rules = (ROOT / 'Welding/WeldRules.cs').read_text()
        for handler, helper in [('Engine','IsEngine'),('Gimbal','IsGimbal'),('RCS','IsRcs'),('RCSAnimation','IsRcsAnimation')]:
            self.assertIn('"'+handler+'"', (ROOT / 'Welding/WeldHandlerRegistry.cs').read_text())
            self.assertIn(helper+'(string name) => Find(name)?.Handler == "'+handler+'"',rules)
    def test_dispatch(self):
        for file, token in [('WeldModuleProcessor','WeldRules.IsEngine(type)'),('WeldModuleProcessor','WeldRules.IsRcs(type)'),('WeldAnimationProcessor','WeldRules.IsRcsAnimation(type)'),('WeldTransformMapper','WeldRules.IsGimbal('),('WeldEffectsProcessor','IsWeldRcs(m) && s.RcsThrusterNames.ContainsKey(m)'),('WeldPlanBuilder','WeldRules.IsRcs(m.ModuleName)'),('WeldPlanValidator','WeldRules.IsEngine(name)'),('WeldPlanValidator','WeldRules.IsRcs(name)')]:
            self.assertIn(token, FILES[file] if file in FILES else (ROOT / "Welding" / (file + ".cs")).read_text())
