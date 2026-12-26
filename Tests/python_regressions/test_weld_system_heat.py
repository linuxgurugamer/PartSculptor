"""SystemHeat controllers are linked by ID; see Tests/WELD_SYSTEMHEAT_0.0.7.xx.md for the in-game checks."""
import unittest
from weld_sources import ROOT, FILES, method

HEAT = (ROOT / 'Welding/Processing/WeldSystemHeatProcessor.cs').read_text()
CFG = (ROOT.parent / 'GameData/PartSculptor/Rules.cfg').read_text()


class WeldSystemHeat(unittest.TestCase):
    def test_project_and_planner_order(self):
        self.assertIn('WeldSystemHeatProcessor.cs', (ROOT / 'PartSculptor.csproj').read_text())
        plan = FILES['WeldPlan']
        order = [plan.index(name + '(result, removeFunctionality);') for name in
                 ('PlanDuplicateEngineModules', 'PlanWeldSystemHeat', 'PlanGeneralWeldModules')]
        self.assertEqual(order, sorted(order))
        self.assertIn('if (handler?.DedicatedPlanner == true)',
                      method(FILES['WeldModuleProcessor'], 'static void PlanGeneralWeldModules('))

    def test_shipped_rules(self):
        for module, action, handler in (
                ('ModuleSystemHeatRadiator', 'Merge', 'SystemHeatRadiator'),
                ('ModuleSystemHeat', 'Retain', 'SystemHeat'),
                ('ModuleSystemHeatColorAnimator', 'Retain', 'SystemHeat')):
            self.assertIn(f'module = {module}\n        action = {action}\n        handler = {handler}', CFG)

    def test_additive_values(self):
        merge = method(HEAT, 'static void MergeWeldSystemHeatRadiator(')
        for token in ('"maxEnergyTransfer"', '"convectiveArea"', 'MergeWeldResourceRates(result, modules)', 'temperatureCurve'):
            self.assertIn(token, merge)

    def test_ids_are_assigned_without_a_merge_rule(self):
        plan = method(HEAT, 'static void PlanWeldSystemHeat(')
        self.assertIn('AssignSystemHeatIds(heats', plan)
        self.assertIn('AssignSystemHeatIds(radiators', plan)
        self.assertIn('BindSystemHeatConsumers(sources, heats)', plan)


if __name__ == '__main__':
    unittest.main()
