"""Source integration and independent coordinate cases; KSP runtime is not exercised."""
from pathlib import Path
import unittest
ROOT=Path(__file__).resolve().parents[2]
MAIN=(ROOT/'PartSculptor/PartSculptor.cs').read_text()
FIX=(ROOT/'PartSculptor/AttachmentLoadFix.cs').read_text()
class ServoChain528(unittest.TestCase):
    def test_unscaled_rotor_inherits_recovery_not_scale(self):
        gate=MAIN.split('internal bool NeedsStockServoRecovery',1)[1].split('private bool PrepareFlightServoModel',1)[0]
        self.assertIn('if (HasRequestedStretch) return true;',gate)
        self.assertIn('ancestor != null && HasStockServo(ancestor)',gate)
        self.assertIn('scaler.HasRequestedStretch',gate)
        prep=MAIN.split('private bool PrepareFlightServoModel()',1)[1].split('public override void OnInitialize',1)[0]
        self.assertIn('if ((requested - Vector3.one).sqrMagnitude > 1e-10f)\n                model.localScale',prep)
        self.assertIn('if (!HasRequestedStretch && !IsServoMovingNode(node, movingNodes))',MAIN)
    def test_downstream_join_is_relevant_and_refreshed_top_down(self):
        self.assertIn('bool relevant = servoJoin ||',FIX)
        self.assertIn('parentModule.NeedsStockServoRecovery',FIX)
        self.assertIn('if (servoJoin && !RefreshServoJoin(child, parent, childNode, parentNode)) return;',FIX)
        self.assertIn('return servoRestoredNodeIds.Contains(node.id);',MAIN)
        self.assertLess(FIX.index('RestoreConnection(child, parent);'),FIX.index('RestoreSubtree(child, visited);'))
    def test_recheck_unchanged_local_nodes_for_all_relevant_joins(self):
        self.assertNotIn('if (!servoJoin && wasObserved',FIX)
        self.assertIn('Time.frameCount - latestScheduleFrame >= RecoveryWatchFrames',FIX)
        self.assertIn('recoveryStarted && (Input.GetMouseButtonDown(0)',FIX)
    def test_gap_save_refreshes_both_ends_and_retains_prior_if_unresolved(self):
        save=FIX.split('void CaptureGap(',1)[1].split('internal bool FindSavedGap',1)[0]
        self.assertLess(save.index('!RefreshServoJoin('),save.index('Vector3 worldGap'))
        self.assertIn('savedGaps.TryGetValue(key, out previousGap)',save)
        self.assertIn('parentModule.RefreshServoJoinForLoad(parentNode)',save)
        self.assertIn('childModule.RefreshServoJoinForLoad(childNode)',save)
    def test_probe_prejoint_callback_refreshes_rotor(self):
        pre=MAIN.split('public override void OnStartBeforePartAttachJoint',1)[1].split('private void CapturePrefabNodes',1)[0]
        self.assertLess(pre.index('parentModule.RestoreFlightServoNodesBeforeJoint();'),pre.index('\n            RestoreFlightServoNodesBeforeJoint();'))
        self.assertIn('AttachmentLoadFix.LogFlightServoJoin(part, part.parent);',pre)
        log=FIX.split('internal static void LogFlightServoJoin',1)[1].split('internal bool FindSavedGap',1)[0]
        self.assertNotIn('MoveSubtree(',log)
        self.assertIn('world gap=',log)
    def test_chain_reference_no_second_scale_and_preserved_gap(self):
        # Independent 1-D reference: upstream translation carries the rotor
        # and probe once; the rotor's own local offset is never multiplied
        # by the piston scale. A late stock write is corrected independently.
        for scale in (.5,2.,3.):
            for intended_gap in (0.,.07):
                piston_tip=.8*scale
                rotor_bottom=.8
                probe_bottom=rotor_bottom+.25+intended_gap
                delta=piston_tip-rotor_bottom
                rotor_bottom+=delta
                probe_bottom+=delta
                rotor_tip=rotor_bottom+.25
                probe_bottom+=.12 # late stock placement error
                for _ in range(5):
                    probe_bottom+=rotor_tip+intended_gap-probe_bottom
                    self.assertAlmostEqual(probe_bottom,piston_tip+.25+intended_gap)
