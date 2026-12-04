"""Source checks; real servo motion requires KSP/Breaking Ground."""
from pathlib import Path
import unittest
ROOT = Path(__file__).resolve().parents[2] / 'PartSculptor'
UI = (ROOT / 'PartSculptorControlsWindow.cs').read_text()
CORE = (ROOT / 'PartSculptor.cs').read_text()

class ControlsAndPiston(unittest.TestCase):
    def test_shared_staging(self):
        self.assertIn('StageControlsAxis(axis, changed)', UI)
        self.assertIn('StageControlsAxis(axis, next.ToString', UI)
        self.assertIn('ScaleMath.GizmoAxes(before.x, before.y, before.z', UI)
        self.assertIn('controlsScaleDirty[i] = false', UI)
        self.assertIn('GUI.enabled = enabled && HasControlsScaleChange()', UI)
        self.assertIn('GUI.enabled = enabled;', UI.split('private void DrawControlsScaleRow()',1)[1])

    def test_piston_distance_units(self):
        self.assertIn('public float pistonTravelScale = 1f', CORE)
        self.assertIn('float ratio = travelScale / prior', CORE)
        self.assertIn('(Vector2)hard.GetValue(native) * travelScale', CORE)
        self.assertIn('(float)target.GetValue(piston) * ratio', CORE)
        self.assertIn('ApplyStockPistonTravel(requested.y, false)', CORE)
        self.assertIn('ApplyStockPistonTravel(newScale.y, true)', CORE)
        self.assertIn('ApplyStockPistonTravel(Target.y, true)', CORE)
        self.assertIn('Expansions.Serenity.ModuleRoboticServoPiston', CORE)
