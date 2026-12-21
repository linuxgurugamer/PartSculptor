"""Source integration checks; KSP flight validation is still required."""
import unittest
from pathlib import Path
root = Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE
exporter = EXPORT_SOURCE
runtime = (root / 'PartSculptor/Welding/Runtime/ModuleWeldedControlSurface.cs').read_text()
plan = exporter.split('static void PlanWeldControlSurfaces(', 1)[1].split('static void PlanWeldAnimationPathNames(', 1)[0]

class WeldAeroFrameTests(unittest.TestCase):
    def test_export_independent_frames_and_points(self):
        for token in ['ModuleWeldedControlSurface.OriginalFrame(surface)', 'root.InverseTransformPoint(originalFrame.position)',
                      'Quaternion.Inverse(root.rotation) * originalFrame.rotation', 'source.Part.CoLOffset', 'source.Part.CoPOffset',
                      'renamed + "_frame"', 'renamed + "_lift"', 'renamed + "_pressure"', 'Parent = null',
                      'while (!used.Add(name))', 'definition.SetValue("name", WeldRules.ControlSurfaceOutputName, true)']:
            self.assertIn(token, plan)
        self.assertIn('WriteLegacyTransforms(w, null);', exporter)
        self.assertIn('Compile Include="Welding\\Runtime\\ModuleWeldedControlSurface.cs"', (root / 'PartSculptor/PartSculptor.csproj').read_text())

    def test_live_control_settings(self):
        for name in ['ignorePitch', 'ignoreRoll', 'ignoreYaw', 'authorityLimiter', 'ctrlSurfaceRange',
                     'ctrlSurfaceArea', 'deflectionLiftCoeff', 'deployInvert', 'partDeployInvert', 'mirrorDeploy', 'usesMirrorDeploy']:
            self.assertIn('definition.SetValue("' + name + '",', plan)
            self.assertIn('surface.' + name, plan)

    def test_stock_control_law_and_scoped_force_points(self):
        self.assertIn('baseTransform = frame;', runtime)
        for method in ['FixedCtrlSurfaceUpdate', 'CtrlSurfaceEditorUpdate']:
            self.assertIn('base.' + method + '(', runtime)
        self.assertIn('base.FixedUpdate();', runtime)
        self.assertIn('base.OnCenterOfLiftQuery(qry);', runtime)
        self.assertIn('part.transform.InverseTransformPoint(liftPoint.position)', runtime)
        self.assertIn('part.transform.InverseTransformPoint(pressurePoint.position)', runtime)
        self.assertEqual(runtime.count('finally'), 2)
        self.assertEqual(runtime.count('part.CoLOffset = savedLift;'), 2)
        self.assertEqual(runtime.count('part.CoPOffset = savedPressure;'), 2)
        self.assertNotIn('AddForce', runtime)
        self.assertNotIn('AddTorque', runtime)

    def test_validate_config_bindings(self):
        for field in ['weldFrameName', 'weldLiftPointName', 'weldPressurePointName']:
            self.assertIn('"' + field + '"', plan)
        self.assertIn('Weld control surface bindings were changed in the config preview', exporter)
        self.assertIn('controlSurfaces.Length != expectedControlSurfaces.Length', exporter)
        self.assertIn('if (!BindFrame()) return;', runtime)

if __name__ == '__main__': unittest.main()
