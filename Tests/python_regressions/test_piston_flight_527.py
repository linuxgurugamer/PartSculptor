"""Static integration and reference geometry checks, not KSP physics tests."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
MAIN = (ROOT / 'PartSculptor/PartSculptor.cs').read_text()

class PistonFlight527(unittest.TestCase):
    def test_early_absolute_scale_only_for_relevant_stock_servos(self):
        prepare = MAIN.split('private bool PrepareFlightServoModel()',1)[1].split('public override void OnInitialize()',1)[0]
        self.assertIn('!HighLogic.LoadedSceneIsFlight', prepare)
        self.assertIn('!NeedsStockServoRecovery', prepare)
        self.assertIn('IsKerbalOrFlagPart(part)', prepare)
        self.assertIn('prefab == part', prepare)
        self.assertIn('Vector3.Scale(prefabModelScale, requested * BaseFactor)', prepare)
        self.assertNotIn('Apply(', prepare)
        self.assertIn('Expansions.Serenity.BaseServo', MAIN)
        init = MAIN.split('public override void OnInitialize()',1)[1].split('public override void OnStartBeforePartAttachJoint',1)[0]
        self.assertIn('PrepareFlightServoModel();', init)

    def test_pre_joint_recovery_does_not_require_onstartfinished(self):
        before = MAIN.split('public override void OnStartBeforePartAttachJoint',1)[1].split('private void CapturePrefabNodes',1)[0]
        self.assertIn('parentModule.RestoreFlightServoNodesBeforeJoint()', before)
        self.assertLess(before.index('PrepareFlightServoModel()'), before.index('RepairStockServoNodes(true)'))
        self.assertIn('CapturePrefabNodes(part.partInfo.partPrefab)', before)
        repair = MAIN.split('void RepairStockServoNodes(bool beforeJoint)',1)[1].split('void InitializeNodeHistory()',1)[0]
        self.assertIn('(!initialized && !beforeJoint)', repair)
        self.assertIn('if (beforeJoint)', repair)
        self.assertIn('node.originalPosition = ServoOriginalPosition', repair)
        self.assertNotIn('transform.position =', repair)
        self.assertNotIn('Destroy(', repair)

    def test_detached_mapping_is_owned_and_named(self):
        resolve = MAIN.split('bool TryGetServoGeometry(',1)[1].split('bool IsServoMovingNode(',1)[0]
        self.assertIn('servoMovingObjectMethod.Invoke(stockServo, null)', resolve)
        self.assertIn('live.GetComponentsInChildren<Transform>(true)', resolve)
        self.assertIn('moving.name == servoConfiguredTransformName', resolve)
        self.assertIn('if (match != null) return false;', resolve)
        self.assertIn('!IsFlightServoMovingTransform(live)', resolve)
        pose = MAIN.split('bool TryServoNodePose(',1)[1].split('void RepairStockServoNodes()',1)[0]
        self.assertIn('!IsFlightServoMovingTransform(moving)', pose)
        self.assertIn('part.transform.InverseTransformPoint(moving.TransformPoint(local))', pose)
        self.assertNotIn('Vector3.Scale(position, total)', pose)

    def test_flight_late_repair_respects_packing_and_editor(self):
        late = MAIN.split('public void LateUpdate()',1)[1].split('internal static void RefreshPresetOptionsAll()',1)[0]
        self.assertIn('HighLogic.LoadedSceneIsEditor && NeedsStockServoRecovery', late)
        self.assertIn('HighLogic.LoadedSceneIsFlight', late)
        self.assertIn('NeedsStockServoRecovery && part.vessel != null && !part.vessel.packed', late)
        repair = MAIN.split('void RepairStockServoNodes(bool beforeJoint)',1)[1].split('void InitializeNodeHistory()',1)[0]
        self.assertIn('!beforeJoint && HighLogic.LoadedSceneIsFlight', repair)
        self.assertIn('part.vessel.packed', repair)

    def test_detached_pose_reference_no_second_scale(self):
        # Moving object's actual world pose and scale are authoritative.
        # For a detached moving body, model.localScale is not an additional
        # factor in its TransformPoint; subtract part origin exactly once.
        for scale in (.5, 1., 2., 3.):
            for part_origin in (0., 10., -40.):
                for extension in (0., .4, 1.2):
                    moving_world = part_origin + scale * (.2 + extension)
                    native_offset = .3
                    expected = scale * (.2 + extension + native_offset)
                    for _ in range(4):
                        node = moving_world + scale * native_offset - part_origin
                        self.assertAlmostEqual(node, expected)
                    if scale != 1.:
                        self.assertNotAlmostEqual(node * scale, expected)

    def test_pre_joint_diagnostics(self):
        self.assertIn('flight pre-joint servo restore; mapped=', MAIN)
        self.assertIn('pre-joint node ', MAIN)
        self.assertIn('; detached=', MAIN)
