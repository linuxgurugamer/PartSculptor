"""Static integration and independent coordinate reference tests; no Unity runtime."""
from pathlib import Path
import unittest
ROOT=Path(__file__).resolve().parents[2]
MAIN=(ROOT/'PartSculptor/PartSculptor.cs').read_text()
FIX=(ROOT/'PartSculptor/AttachmentLoadFix.cs').read_text()
REPAIR=FIX.split('internal static void RestoreFlightServoChildBeforeJoint(',1)[1].split('static bool FiniteVector',1)[0]
GUARD=FIX.split('static bool CollectUnboundFlightSubtree(',1)[1].split('internal bool TrySavedConnection',1)[0]
class FlightServoPlacement529(unittest.TestCase):
    def test_repair_runs_in_child_prejoint_after_node_restore(self):
        before=MAIN.split('public override void OnStartBeforePartAttachJoint',1)[1].split('internal bool FlightServoNodeReady',1)[0]
        self.assertLess(before.index('parentModule.RestoreFlightServoNodesBeforeJoint();'),before.index('AttachmentLoadFix.RestoreFlightServoChildBeforeJoint(part, part.parent);'))
        self.assertEqual(MAIN.count('AttachmentLoadFix.RestoreFlightServoChildBeforeJoint('),1)
        self.assertIn('servoRestoredNodeIds.Contains(node.id)',MAIN)
    def test_confirmed_saved_stack_join_only(self):
        for x in ('child.parent != parent','child.vessel != parent.vessel','!p.NeedsStockServoRecovery','!c.FlightPlainChildReady','TrySavedConnection','child.srfAttachNode.attachedPart == parent','!p.FlightServoNodeReady(parentNode)','FindSavedGap','no saved editor gap'):
            self.assertIn(x,REPAIR)
        self.assertLess(REPAIR.index('!p.FlightServoNodeReady'),REPAIR.index('MoveSubtree('))
    def test_safety_before_any_transform_writes(self):
        for x in ('member.attachJoint != null','member.PermanentGroundContact','m.IsStockServoPart','!body.isKinematic','!vessel.packed','!member.packed','FlightGlobals.ready','GetComponentsInChildren<Joint>(true)','CollectUnboundFlightSubtree(next, vessel, found)'):
            self.assertIn(x,GUARD)
        self.assertLess(REPAIR.index('CollectUnboundFlightSubtree'),REPAIR.index('MoveSubtree('))
        self.assertLess(REPAIR.index('MoveSubtree('),REPAIR.index('Physics.SyncTransforms();'))
        self.assertNotIn('Destroy(',REPAIR)
    def test_no_double_offset_to_neutral_position(self):
        self.assertIn('root.transform.InverseTransformPoint(member.transform.position) - member.orgPos',REPAIR)
        self.assertIn('foreach (Part member in neutralPositions) member.orgPos += originalDelta;',REPAIR)
        self.assertNotIn('orgRot =',REPAIR)
        for live,neutral,expected in ((2.,2.,1.5),(2.,1.5,1.5),(2.,.5,1.5)):
            corrected=neutral+(expected-live if abs(live-neutral)<.002 else 0)
            self.assertAlmostEqual(corrected,1.5 if neutral>=1.5 else .5)
    def test_rotor_probe_alignment_reference_with_intentional_gap(self):
        for scale in (.5,2.,3.):
            for gap in (0.,.07,-.04):
                rotor_top=scale*.8+.25
                probe_bottom=rotor_top+gap+.4
                descendant=probe_bottom+.3
                for _ in range(3):
                    delta=rotor_top+gap-probe_bottom
                    probe_bottom+=delta; descendant+=delta
                    self.assertAlmostEqual(probe_bottom,rotor_top+gap)
                    self.assertAlmostEqual(descendant-probe_bottom,.3)
    def test_late_diagnostics_read_only(self):
        self.assertIn('"post-start"',MAIN)
        self.assertIn('"frame+"',MAIN)
        self.assertIn('flight pre-joint placement corrected',FIX)
        self.assertIn('flight pre-joint placement skipped:',FIX)
        log=FIX.split('internal static void LogFlightServoJoin',1)[1].split('internal bool FindSavedGap',1)[0]
        self.assertNotIn('MoveSubtree(',log)
        self.assertIn('attach joint=',log)
