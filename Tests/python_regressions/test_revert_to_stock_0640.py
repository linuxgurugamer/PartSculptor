"""Static integration contracts for the shared native-baseline reset."""
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2]
MAIN = (ROOT / 'PartSculptor/PartSculptor.cs').read_text()
UI = (ROOT / 'PartSculptor/PartSculptorControlsWindow.cs').read_text()
RESET = MAIN.split('public void RevertToStock()', 1)[1].split('private void ReportStockRevert', 1)[0]

class RevertToStock0640(unittest.TestCase):
    def test_shared_editor_action(self):
        self.assertIn('[KSPEvent(guiActiveEditor = true, guiName = "Revert to stock",', MAIN)
        self.assertIn('GUILayout.Button("Revert to stock", actionStyle, actionSize)) RevertToStock();', UI)
        self.assertIn('GUI.enabled = revertEnabled && CanRevertToStock;', UI)
        self.assertIn('if (!CanRevertToStock) return;', RESET)

    def test_symmetry_preflight_and_single_undo(self):
        self.assertIn('part.symmetryCounterparts', RESET)
        self.assertIn('!other.CanRevertToStock', RESET)
        self.assertLess(RESET.index('CanSetProceduralGeometry'), RESET.index('EditorUndoSupport.RecordBeforeChange()'))
        self.assertEqual(RESET.count('EditorUndoSupport.RecordBeforeChange()'), 1)
        self.assertLess(RESET.index('EditorUndoSupport.RecordBeforeChange()'), RESET.index('m.faceMorph.SetProceduralGeometry'))

    def test_clear_topology_and_all_morph_fields(self):
        self.assertLess(RESET.index('CaptureSurfaceAttachments()'), RESET.index('m.faceMorph.SetProceduralGeometry'))
        self.assertIn('m.faceMorph.SetProceduralGeometry(emptyRings, emptyVertices, out error)', RESET)
        for field in ('proceduralRings.Clear()', 'proceduralVertices.Clear()', 'proceduralVertexVolumeFactor = 1d'):
            self.assertIn(field, RESET)
        for end in ('Bottom', 'Top'):
            for axis in ('X', 'Z', 'TiltX', 'TiltZ', 'OffsetX', 'OffsetZ'):
                self.assertIn('m.morph' + end + axis + ' =', RESET)
        self.assertIn('m.faceMorph.Apply(identity, identity, true, surfaceMotions: contacts)', RESET)

    def test_reset_scale_without_propagating_to_neighbors(self):
        self.assertIn('m.scaleX = m.scaleY = m.scaleZ = 1f;', RESET)
        self.assertIn('m.changeAlreadyValidated = true;', RESET)
        self.assertIn('m.Apply(true, true, false);', RESET)
        for unwanted in ('CommitChange(', 'ScaleDescendants(', 'MatchConnectedFaces(', 'SetMorphFaces('):
            self.assertNotIn(unwanted, RESET)
        self.assertIn('m.scalePreset = m.lastAppliedPreset = "1x uniform";', RESET)

    def test_refresh_staged_controls_and_notify(self):
        for entry in ('m.RefreshDisplays()', 'm.UpdateCalculatedValues()', 'm.LoadNumericTiltFromFace(true)',
                      'controlsScaleDirty[axis] = false', 'controlsPresetDirty = false',
                      'm.RefreshControlsWindowEdits(true)', 'FireEditorShipModified()'):
            self.assertIn(entry, RESET)
