"""Source-level contracts for the revised All Controls layout."""
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
SRC = (ROOT / 'PartSculptor/PartSculptorControlsWindow.cs').read_text()
PRESETS = SRC.split('private void DrawControlsPresets()', 1)[1].split('private static string TotalTiltText', 1)[0]
TILT = SRC.split('private void DrawControlsNumericTilt()', 1)[1].split('// Size the selector', 1)[0]
ACTIONS = SRC.split('private void DrawControlsActions()', 1)[1].split('private void DrawControlsWindowContents', 1)[0]

class ControlsLayout0635(unittest.TestCase):
    def test_left_half_readout(self):
        self.assertIn('(controlsWindowRect.width - 48f) * 0.5f', TILT)
        self.assertEqual(TILT.count('GUILayout.Width(halfWidth)'), 2)
        self.assertLess(TILT.index('GUILayout.Label'), TILT.index('GUILayout.Toggle'))
        self.assertIn('TextAnchor.MiddleLeft', TILT)
        self.assertIn('displayBottomFaceTilt + "\\nTop: " + displayTopFaceTilt', TILT)

    def test_four_preset_shortcuts_share_row(self):
        rows = PRESETS.split('new GUILayout.HorizontalScope()')
        self.assertEqual(len(rows), 3)
        for label in ('Browse presets', 'Repeat preset', 'Reset scale', 'Swap X / Z'):
            self.assertIn('GUILayout.Button("' + label + '"', rows[-1])
        for handler in ('ShowPresets();', 'RepeatPreset();', 'ResetScale();', 'SwapXZ();'):
            self.assertIn(handler, rows[-1])

    def test_action_rows_and_shared_size(self):
        rows = ACTIONS.split('new GUILayout.HorizontalScope()')[1:]
        self.assertEqual(len(rows), 5)
        for row in rows[:4]:
            self.assertEqual(row.count('GUILayout.Button('), 2)
            self.assertEqual(row.count('actionStyle, actionSize)'), 2)
        for row, captions in zip(rows, (('Show face morph handles', 'Reset face morph'),
            ('Show scaling gizmo', 'Show scaled values'), ('Export morphed part...', 'Weld parts...'),
            ('Generate procedural part...', 'Match face to parent now'))):
            for caption in captions:
                self.assertIn('"' + caption + '"', row)
        self.assertIn('GUILayout.Width(actionWidth), GUILayout.Height(actionHeight)', ACTIONS)
        self.assertIn('GUI.enabled = weldEnabled && weldExclusion == null;', rows[2])
        self.assertIn('GUI.enabled = weldEnabled;', rows[2])
        self.assertIn('Cannot weld: ', rows[2])
        self.assertEqual(rows[4].count('GUILayout.Button('), 1)
        self.assertIn('GUILayout.Button("Revert to stock", actionStyle, actionSize)', rows[4])

    def test_action_rows_have_equal_flexible_gaps(self):
        rows = ACTIONS.split('new GUILayout.HorizontalScope()')[1:]
        self.assertEqual(len(rows), 5)
        for row in rows[:4]:
            gaps = row.split('GUILayout.FlexibleSpace();')
            self.assertEqual(len(gaps), 4)
            self.assertEqual([gap.count('GUILayout.Button(') for gap in gaps], [0, 1, 1, 0])
        self.assertEqual([gap.count('GUILayout.Button(') for gap in rows[4].split('GUILayout.FlexibleSpace();')], [0, 1, 0])
