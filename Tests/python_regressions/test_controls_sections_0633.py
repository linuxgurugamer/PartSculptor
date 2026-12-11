"""Static integration checks for the All Controls layout and shared Set action."""
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
SRC = (ROOT / 'PartSculptor/PartSculptorControlsWindow.cs').read_text()
CONTENTS = SRC.split('private void DrawControlsWindowContents(int id)', 1)[1].split('private static void DrawControlsWindowForSelectedPart', 1)[0]
SCALE = SRC.split('private void ApplyControlsScale()', 1)[1].split('private void SetControlsPerPartLock', 1)[0]
ROW = SRC.split('private void DrawControlsScaleRow()', 1)[1].split('private void DrawControlsPresets()', 1)[0]

class ControlsSections0633(unittest.TestCase):
    def test_readouts_are_pinned(self):
        before, scroll = CONTENTS.split('GUILayout.BeginScrollView', 1)
        for name in ('displayVolume', 'displayDryMass', 'displayDryCost', 'displayCapacity', 'displayScaleSafety', 'displayCareerLimits'):
            self.assertIn(name, before)
            self.assertNotIn(name, scroll)
        self.assertIn('DrawControlsSection("Calculated values");', before)

    def test_four_boxed_sections_in_order(self):
        scroll = CONTENTS.split('GUILayout.BeginScrollView', 1)[1].split('GUILayout.EndScrollView', 1)[0]
        self.assertEqual(scroll.count('new GUILayout.VerticalScope(GUI.skin.box)'), 4)
        headings = ['Scaling', 'Attachment options', 'Morphing', 'Actions']
        positions = [scroll.index('DrawControlsSection("'+h+'");') for h in headings]
        self.assertEqual(positions, sorted(positions))
        self.assertIn('GUILayout.Toggle(ProportionsLocked, WheelProportionsRequired', ROW)
        self.assertIn('DrawControlsSharedToggles();', scroll[positions[1]:positions[2]])
        self.assertIn('DrawControlsNumericTilt();', scroll[positions[2]:positions[3]])
        scaling = scroll[positions[0]:positions[1]]
        self.assertNotIn('DrawControlsSection("Presets");', scroll)
        self.assertEqual(scroll.count('DrawControlsPresets();'), 1)
        self.assertLess(scaling.index('GUI.enabled = enabled && mayScale;'), scaling.index('DrawControlsPresets();'))
        self.assertLess(scaling.index('DrawControlsPresets();'), scaling.index('DrawControlsScaleRow();'))
        self.assertLess(scaling.index('DrawControlsScaleRow();'), scaling.index('GUI.enabled = enabled;'))
        self.assertIn('DrawControlsActions();', scroll[positions[3]:])

    def test_single_scale_row_and_button(self):
        self.assertIn('GUILayout.HorizontalScope()', ROW)
        for axis, label in enumerate(('X (width):', 'Y (height):', 'Z (depth):')):
            self.assertIn('DrawControlsAxis(%d, "%s");' % (axis, label), ROW)
        self.assertEqual(SRC.count('GUILayout.Button("Apply", GUILayout.Width(66f)'), 1)
        self.assertEqual(ROW.count('new GUILayout.HorizontalScope()'), 2)
        axes, apply = ROW.split('new GUILayout.HorizontalScope()', 2)[1:]
        self.assertIn('DrawControlsAxis(2,', axes)
        self.assertNotIn('GUILayout.Button', axes)
        self.assertLess(apply.index('GUILayout.Toggle(ProportionsLocked, WheelProportionsRequired'), apply.index('GUILayout.FlexibleSpace();'))
        self.assertLess(apply.index('GUILayout.FlexibleSpace();'), apply.index('GUILayout.Button("Apply"'))
        self.assertIn('GUI.enabled = enabled && HasControlsScaleChange();', apply)
        self.assertIn('ApplyControlsScale();', ROW)
        self.assertIn('DrawControlsScaleRow();', CONTENTS)

    def test_validation_precedes_mutation(self):
        undo = SCALE.index('EditorUndoSupport.RecordBeforeChange();')
        self.assertIn('TryControlsFloat(controlsScaleText[axis], out value)', SCALE[:undo])
        self.assertIn('value < Settings.MinScale || value > Settings.MaxScale', SCALE[:undo])
        self.assertIn('if (!controlsScaleDirty[axis]) continue;', SCALE[:undo])
        self.assertIn('Vector3 requested = before;', SCALE[:undo])
        self.assertIn('Scale entries conflict with ', SCALE[:undo])
        self.assertNotIn('SetGizmoAxis(', SCALE[:undo])
        self.assertEqual(SCALE.count('EditorUndoSupport.RecordBeforeChange();'), 1)

    def test_existing_linked_and_unlinked_paths(self):
        self.assertIn('if (ProportionsLocked)\n                SetGizmoAxis(first, requested[first]);', SCALE)
        self.assertIn('else if (lockMorphXZ && xz >= 0)', SCALE)
        self.assertIn('SetGizmoAxis(xz, requested[xz]);', SCALE)
        self.assertIn('if (heightFirst) SetGizmoAxis(1, requested.y);', SCALE)
        self.assertIn('if (heightChanged && !heightFirst) SetGizmoAxis(1, requested.y);', SCALE)
        self.assertIn('SetGizmoScale(requested);', SCALE)
        self.assertIn('RefreshControlsWindowEdits(false);', SCALE)

    def test_combined_tilt_readout_and_numeric_editing(self):
        tilt = SRC.split('private void DrawControlsNumericTilt()', 1)[1].split('private void DrawControlsActions()', 1)[0]
        readout = tilt.split('GUILayout.Label("Tilt face"', 1)[0]
        for value in ('"Face Tilt:"', '"Bottom: " + TotalTiltText(displayBottomFaceTilt)', '"Top: " + TotalTiltText(displayTopFaceTilt)'):
            self.assertIn(value, readout)
        self.assertIn('ApplyNumericFaceTilt();', tilt)
        self.assertIn('display.Substring(0, details)', SRC)

    def test_status_visible_outside_scroll(self):
        self.assertIn('GUILayout.Label(string.IsNullOrEmpty(controlsStatus) ? " " : controlsStatus);', CONTENTS.split('GUILayout.EndScrollView();', 1)[1])
