"""Independent stack coordinate cases plus source checks; not a KSP runtime test."""
import unittest
from pathlib import Path
FIX = (Path(__file__).resolve().parents[2]/'PartSculptor/AttachmentLoadFix.cs').read_text()

class RevertStackSpacing(unittest.TestCase):
    def test_three_scaled_tanks_late_prefab_placement(self):
        for half_lengths in ((.5,.5,.5),(.25,.75,.4),(1.5,2.,.8)):
            for gaps in ((0.,0.),(.12,-.08)):
                positions = [0.,2.,4.]
                def restore():
                    for i in (1,2):
                        expected = positions[i-1]+half_lengths[i-1]+half_lengths[i]+gaps[i-1]
                        delta = expected-positions[i]
                        if abs(delta)>=.002:
                            for j in range(i,3): positions[j]+=delta
                restore()
                correct=positions.copy()
                # KSP rewrites part positions, but local node positions do not change.
                positions[:] = [0.,2.,4.]
                restore()
                for actual,expected in zip(positions,correct):
                    self.assertAlmostEqual(actual,expected)
                restore()
                for actual,expected in zip(positions,correct):
                    self.assertAlmostEqual(actual,expected)
                positions[:] = [v+100 for v in positions]
                restore()
                for actual,expected in zip(positions,correct):
                    self.assertAlmostEqual(actual,expected+100)
    def test_recovery_is_bounded_and_edit_safe(self):
        self.assertIn('Input.GetMouseButton(0)',FIX)
        self.assertIn('p.parent != originalParent',FIX)
        self.assertIn('Time.frameCount - latestScheduleFrame >= RecoveryWatchFrames',FIX)
        self.assertIn('if (!FiniteVector(delta) || delta.sqrMagnitude',FIX)
        self.assertNotIn('ObservedJoin',FIX)
        self.assertIn('MoveSubtree(child, delta, null, new HashSet<Part>());',FIX)
