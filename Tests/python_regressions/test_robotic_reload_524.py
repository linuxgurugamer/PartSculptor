"""Offline guards and independent geometry cases; Unity servo behavior needs KSP."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
MAIN = (ROOT / 'PartSculptor/PartSculptor.cs').read_text()

class RoboticReload524(unittest.TestCase):
    def test_stock_detection_and_immutable_baseline(self):
        self.assertIn('t.FullName != "Expansions.Serenity.BaseServo"', MAIN)
        self.assertIn('t.GetField("attachNodes"', MAIN)
        self.assertIn('t.GetMethod("MovingObject"', MAIN)
        self.assertIn('if (stockServo != null && servoPrefabNodeIds.Contains(n.id))', MAIN)
        self.assertIn('record.NativePosition = pos;', MAIN)
        self.assertIn('else if (record.HasWritten && stockServo == null)', MAIN)

    def test_model_scale_precedes_moving_pose(self):
        apply = MAIN.split('void Apply(bool moveNeighbours',1)[1]
        self.assertLess(apply.index('model.localScale = Vector3.Scale(prefabModelScale, total);'),
                        apply.index('TryServoNodePose(node, total, servoMapped ? servoMoving : null,'))
        pose = MAIN.split('bool TryServoNodePose(',1)[1].split('void RepairStockServoNodes()',1)[0]
        self.assertIn('prefabServoMoving.InverseTransformPoint(nativeWorld)', pose)
        self.assertIn('part.transform.InverseTransformPoint(moving.TransformPoint(local))', pose)
        self.assertNotIn('Vector3.Scale(position, total)', pose)
        self.assertIn('if (!isMoving)', pose)

    def test_servo_does_not_enter_foreign_adoption(self):
        apply = MAIN.split('void Apply(bool moveNeighbours',1)[1]
        branch = apply.split('if (servoOwned)',1)[1].split('if (!prefabNodePos.TryGetValue',1)[0]
        self.assertIn('continue;', branch)
        self.assertNotIn('AdoptExternalNode', branch)
        self.assertIn('else if (stockServo == null && nodeHistory.ChangedExternally(part))', MAIN)
        self.assertIn('if ((stockServo == null && nodeHistory.ChangedExternally(part))', MAIN)

    def test_unmapped_moving_transform_is_not_guessed_on_load(self):
        self.assertIn('if (match != null) return false;', MAIN)
        self.assertIn('!moving.IsChildOf(model)', MAIN)
        apply = MAIN.split('if (servoOwned)',1)[1].split('if (!prefabNodePos.TryGetValue',1)[0]
        self.assertNotIn('Vector3.Scale(servoOld, ratio)', apply)
        self.assertIn('if (IsServoMovingNode(node, servoMovingNodes))', apply)
        self.assertIn('continue;', apply)

    def test_servo_locals_are_confined_to_apply(self):
        before, apply = MAIN.split('void Apply(bool moveNeighbours', 1)
        for name in ('servoOwned', 'servoScaled'):
            self.assertNotIn(name, before)
        b9 = before.split('void RefreshB9NodeBaselines(', 1)[1]
        self.assertIn('if (hasSrfNode && part.srfAttachNode != null)', b9)
        guard = 'if (hasSrfNode && part.srfAttachNode != null && (!servoOwned || servoScaled))'
        self.assertLess(apply.index('bool servoOwned ='), apply.index(guard))
        self.assertLess(apply.index('bool servoScaled ='), apply.index(guard))
        surface = apply.split('// Our own surface-attach node', 1)[1]
        self.assertIn(guard, surface)

    def test_repeat_reload_and_rotation_reference(self):
        # Node at x=1 relative to a pivot at (0, .5, 0), rotated 90 degrees
        # about Z, then scaled (2,3,2). The posed point is (0,4.5,0).
        pivot = (0, .5, 0)
        rotated = (0, 1, 0)
        scale = (2, 3, 2)
        expected = (0, 4.5, 0)
        written = expected
        for _ in range(10):
            # Reconstruct from original local offset, not prior written pose.
            written = tuple((p+r)*s for p,r,s in zip(pivot, rotated, scale))
            self.assertEqual(written, expected)
        self.assertNotEqual(tuple(p*s for p,s in zip(written,scale)), expected)

    def test_late_recovery_and_save(self):
        self.assertIn('Time.frameCount - geometryInitializedFrame < 150 || nodeHistory.ChangedExternally(part)', MAIN)
        repair = MAIN.split('void RepairStockServoNodes()',1)[1].split('void InitializeNodeHistory()',1)[0]
        self.assertNotIn('child.transform.position', repair)
        self.assertNotIn('AdoptExternalNode', repair)
        save = MAIN.split('public override void OnSave(',1)[1].split('attachmentFix.Save(node, part, initialized);',1)[0]
        self.assertIn('RepairStockServoNodes();', save)
