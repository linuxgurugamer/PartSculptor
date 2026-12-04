"""Source-level checks for staged scale adjustment buttons."""
from pathlib import Path
import unittest

SRC = (Path(__file__).resolve().parents[2] / 'PartSculptor/PartSculptorControlsWindow.cs').read_text()
STEP = SRC.split('private void StepControlsAxis(', 1)[1].split('private void DrawControlsAxis(', 1)[0]
AXIS = SRC.split('private void DrawControlsAxis(', 1)[1].split('private void DrawControlsScaleRow()', 1)[0]

class ControlsScaleSteps(unittest.TestCase):
    def test_buttons_flank_compact_field(self):
        self.assertLess(AXIS.index('GUILayout.Button("-"'), AXIS.index('GUILayout.TextField'))
        self.assertLess(AXIS.index('GUILayout.TextField'), AXIS.index('GUILayout.Button("+"'))
        self.assertIn('GUILayout.Width(fieldWidth)', AXIS)
        self.assertIn('StepControlsAxis(axis, -ControlsScaleStep)', AXIS)
        self.assertIn('StepControlsAxis(axis, ControlsScaleStep)', AXIS)

    def test_staged_and_clamped(self):
        self.assertIn('ControlsScaleStep = 0.05f', SRC)
        self.assertIn('TryControlsFloat', STEP)
        self.assertIn('Mathf.Clamp(value + delta, Settings.MinScale, Settings.MaxScale)', STEP)
        self.assertIn('controlsScaleDirty[axis] = true', STEP)
        self.assertNotIn('SetGizmo', STEP)
