"""Static integration checks and independent piston scaling reference cases.
Actual stock servo execution requires KSP; these are not runtime Unity tests.
"""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
UI = (ROOT/'PartSculptor/ProceduralGeometryTool.cs').read_text()
MAIN = (ROOT/'PartSculptor/PartSculptor.cs').read_text()

class AllRingsPiston526(unittest.TestCase):
    def test_draw_all_with_selected_preview_last(self):
        draw = UI.split('private void DrawRingOutline(',1)[1].split('private void DrawSingleRing(',1)[0]
        self.assertIn('i < module.ProceduralRings.Count', draw)
        self.assertIn('if (i != selectedRing)', draw)
        self.assertIn('DrawSingleRing(module, camera, module.ProceduralRings[i], false)', draw)
        self.assertTrue(draw.index('DrawSingleRing(module, camera, ring, true)') > draw.index('module.ProceduralRings[i], false'))
        self.assertIn('ring = dragging >= 0 ? previewRing : module.ProceduralRings[selectedRing]', UI)

    def test_any_ring_handle_selects_its_own_ring(self):
        update = UI.split('private bool UpdateHandlesInternal(',1)[1].split('private void DrawRingOutline(',1)[0]
        self.assertIn('ringIndex < module.ProceduralRings.Count', update)
        self.assertIn('ring = module.ProceduralRings[ringIndex]', update)
        self.assertIn('nearestRing = ringIndex', update)
        self.assertLess(update.index('selectedRing = nearestRing'), update.index('dragRingIndex = selectedRing'))
        self.assertLess(update.index('ring = module.ProceduralRings[selectedRing]'), update.index('originalRing = previewRing = ring'))
        self.assertIn('rings[dragRingIndex] = previewRing', update)

    def test_native_anchor_not_scaled_for_moving_node(self):
        method = MAIN.split('Vector3 ServoOriginalPosition(',1)[1].split('bool TryServoNodePose(',1)[0]
        self.assertIn('IsServoMovingNode(node, movingNodes) ? prefabNodeOrigPos[node.id]',method)
        self.assertIn('Vector3.Scale(prefabNodeOrigPos[node.id], total)',method)
        self.assertIn('node.originalPosition = ServoOriginalPosition(node, total, movingNodes)', MAIN)
        self.assertIn('node.originalPosition = ServoOriginalPosition(node, total, servoMovingNodes)', MAIN)
        self.assertNotIn('Vector3.Scale(servoOld, ratio)', MAIN)

    def test_mapping_uses_config_and_validated_marker(self):
        self.assertIn('t.GetField("servoAttachNodes"', MAIN)
        self.assertIn('t.GetField("servoTransformName"', MAIN)
        self.assertIn('servoConfiguredMovingIds.Contains(node.id)', MAIN)
        self.assertIn('nativeMarker.name == liveMarker.name', MAIN)
        self.assertIn('nativeMarker.IsChildOf(prefabServoMoving) && liveMarker.IsChildOf(moving)', MAIN)
        self.assertIn('nativeMarker.InverseTransformPoint(nativeWorld)', MAIN)
        self.assertIn('liveMarker.TransformPoint(', MAIN)

    def test_late_editor_recovery_without_moving_flight_parts(self):
        late = MAIN.split('public void LateUpdate()',1)[1].split('internal static void RefreshPresetOptionsAll()',1)[0]
        self.assertIn('initialized && stockServo != null && HighLogic.LoadedSceneIsEditor && NeedsStockServoRecovery', late)
        self.assertLess(late.index('RepairStockServoNodes()'), late.index('if (!shipNotificationPending'))
        repair = MAIN.split('void RepairStockServoNodes()',1)[1].split('void InitializeNodeHistory()',1)[0]
        self.assertNotIn('child.transform.position', repair)

    def test_piston_extension_and_multiple_scale_changes_reference(self):
        # Native pivot height .2, moving-end offset .3. An extension of .4
        # moves the pivot to .6 in model space. Scale each coordinate once.
        native_pivot, offset = .2, .3
        for extension in (0., .4, 1.2):
            for scale in (1., 1.5, 2., 3., .5, 1., 2.):
                tip = scale * (native_pivot + extension + offset)
                node = scale * (native_pivot + extension) + scale * offset
                self.assertAlmostEqual(node, tip)
                if scale != 1.:
                    bad_node = scale * (native_pivot + extension) + scale * scale * offset
                    self.assertNotAlmostEqual(bad_node, tip)
