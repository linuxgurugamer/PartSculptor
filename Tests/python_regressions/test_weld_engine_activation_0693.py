"""Source contracts; not execution of KSP's Activate implementation."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
E = (ROOT/'PartSculptor/MorphedPartExporter.cs').read_text()
S = (ROOT/'PartSculptor/PartSculptor.cs').read_text(encoding='utf-8-sig')
class WeldEngineActivation(unittest.TestCase):
    def test_distinct_color_controllers(self):
        key = E.split('static string GeneralWeldKey(',1)[1].split('static ConfigNode MergeGeneralWeldDefinition(',1)[0]
        self.assertIn('property + "\\n" + WeldSignature(module)',key)
    def test_lift_node_validation(self):
        lift = E.split('static bool NormalizeWeldLiftingSurfaceNodes(',1)[1].split('static string AddWeldReport(',1)[0]
        for token in ('ModuleLiftingSurface', 'cfg.HasValue(prefix + id)', 'module.SetValue("nodeEnabled", "False", true)'):
            self.assertIn(token,lift)
        self.assertIn('if (NormalizeWeldLiftingSurfaceNodes(cfg))',E)
    def test_active_thrust_transforms(self):
        check = E.split('static void ValidateWeldThrustTransforms(',1)[1].split('static void PlanWeldEngineTransforms(',1)[0]
        for token in ('if (removeFunctionality) return;', 'thrustVectorTransformName', 'activeInHierarchy', 'GetComponentInParent<Part>() == source.Part', 'if (count == 0)'):
            self.assertIn(token,check)
        self.assertIn('ValidateWeldThrustTransforms(result, removeFunctionality);',E)
    def test_readonly_diagnostics_before_ready(self):
        log = S.split('private void LogWeldEngineStartup(',1)[1].split('private void LogWeldStartup(',1)[0]
        for token in ('LogActivationIL()', 'part.stackIcon', 'field.GetValue(engine)'):
            self.assertIn(token,log)
        self.assertIn('LogWeldEngineStartup("marker OnLoad")',S)
        self.assertIn('LogWeldEngineStartup("marker OnStart")',S)
        self.assertNotIn('ScaleDebug.Enabled',log)
        self.assertNotIn('field.SetValue',log)
    def test_resolve_actual_il_tokens(self):
        log = S.split('private static void LogActivationIL()',1)[1].split('private void LogWeldEngineStartup(',1)[0]
        for token in ('GetILAsByteArray()', 'ModuleVersionId', '0xdd - 48', 'ResolveMember', 'OperandType.InlineSwitch'):
            self.assertIn(token,log)
if __name__ == '__main__': unittest.main()
