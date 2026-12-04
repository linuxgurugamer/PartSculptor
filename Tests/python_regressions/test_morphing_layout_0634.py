"""Source-level contracts for the compact Morphing layout."""
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
SRC = (ROOT / 'PartSculptor/PartSculptorControlsWindow.cs').read_text()
TILT = SRC.split('private void DrawControlsNumericTilt()', 1)[1].split('private void DrawControlsActions()', 1)[0]

class MorphingLayout0634(unittest.TestCase):
    def test_lock_and_readouts_share_row(self):
        readout = TILT.split('float labelWidth', 1)[0]
        self.assertEqual(readout.count('new GUILayout.HorizontalScope()'), 1)
        self.assertIn('GUILayout.Toggle(lockMorphXZ, "Lock X/Z", GUILayout.Width(halfWidth))', readout)
        self.assertIn('(controlsWindowRect.width - 48f) * 0.5f', readout)
        self.assertLess(readout.index('"Face Tilt:"'), readout.index('"Lock X/Z"'))
        self.assertIn('TotalTiltText(displayBottomFaceTilt)', readout)
        self.assertIn('TotalTiltText(displayTopFaceTilt)', readout)
        self.assertEqual(SRC.count('GUILayout.Toggle(lockMorphXZ'), 1)
        self.assertIn('SetControlsPerPartLock(true, choice)', readout)

    def test_compact_selector(self):
        self.assertIn('Mathf.Clamp(controlsWindowRect.width * 0.22f, 80f, 140f)', TILT)
        self.assertIn('new[] { "Bottom", "Top" }, 2,\n                            GUILayout.Width(selectorWidth)', TILT)

    def test_button_is_sibling_of_three_row_column(self):
        group = TILT.split('new GUILayout.HorizontalScope(GUILayout.ExpandHeight(false))', 1)[1]
        rows, button = group.split('if (GUILayout.Button("Apply face tilt"', 1)
        self.assertIn('new GUILayout.VerticalScope(GUILayout.ExpandWidth(true))', rows)
        self.assertEqual(rows.count('new GUILayout.HorizontalScope()'), 3)
        for label in ('Tilt face', 'Tilt X (degrees)', 'Tilt Z (degrees)'):
            self.assertIn('GUILayout.Label("'+label+'"', rows)
        self.assertTrue(rows.rstrip().endswith('}'))
        self.assertIn('GUILayout.ExpandHeight(true)', button)
        self.assertIn('ApplyNumericFaceTilt();', button)
        self.assertIn('TryControlsFloat(controlsTiltXText', button)
        self.assertIn('TryControlsFloat(controlsTiltZText', button)
