"""PAW X/Z lock wiring and independent common-factor reference cases."""
import math
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
MOD = (ROOT/'PartSculptor/PartSculptor.cs').read_text()
MATH = (ROOT/'PartSculptor/ScaleMath.cs').read_text()
CONTROLS = (ROOT/'PartSculptor/PartSculptorControlsWindow.cs').read_text()
RUNNER = (ROOT/'Tests/RegressionRunner/Program.cs').read_text()

class PawXZLock0542(unittest.TestCase):
    def test_paw_both_axes_and_priority(self):
        body = MOD.split('void OnAxisChanged(',1)[1].split('void OnSymAxisChanged(',1)[0]
        self.assertIn('bool linkedXZ = !ProportionsLocked && lockMorphXZ &&', body)
        self.assertIn('(field.name == "scaleX" || field.name == "scaleZ")', body)
        self.assertLess(body.index('if (lockAxes)'), body.index('else if (linkedXZ)'))
        self.assertIn('field.name == "scaleX" ? 0 : 2, uiValue', body)
        self.assertIn('scaleY = before.y;', body)

    def test_refresh_and_symmetry(self):
        self.assertIn('CommitChange(before, altered || linkedXZ ? null : field.name, linkedXZ);', MOD)
        self.assertIn('ValidateScaleChange(before, skipLocal, linkedXZ)', MOD)
        self.assertIn('PushToSymmetry(string.IsNullOrEmpty(limitWarning) ? skipLocal : null);', MOD)
        self.assertIn('m.scaleX = scaleX; m.scaleY = scaleY; m.scaleZ = scaleZ;', MOD)

    def test_gizmo_and_controls_share_saved_lock(self):
        self.assertIn('else if (!lockAxes && lockMorphXZ && axis != 1)', MOD)
        self.assertIn('(temporaryLockXZ || (!lockAxes && lockMorphXZ))', MOD)
        self.assertIn('SetGizmoAxis(xz, requested[xz]);', CONTROLS)
        self.assertIn('SetGizmoAxis(first, requested[first]);', CONTROLS)
        self.assertIn('SetGizmoScale(Vector3 target, bool linkedXZ = false)', MOD)
        self.assertIn('SetGizmoScale(dragStartScale);', (ROOT/'PartSculptor/ScaleGizmo.cs').read_text())

    def test_safety_gate_includes_sculpted_volume(self):
        body = MOD.split('bool ValidateScaleChange(',1)[1].split('void WarnOnce(',1)[0]
        self.assertIn('ScaleMath.LimitLinkedXZFactor(requestedFactor,', body)
        self.assertIn('linkedOldVolume, Math.Max(allowed, linkedOldVolume)', body)
        self.assertIn('ProceduralMeshBuilder.VolumeFactor(proceduralRings) * proceduralVertexVolumeFactor', body)
        self.assertIn('scaleY = before.y;', body)
        self.assertIn('else if (targetVolume > allowed', body)
        self.assertIn('Math.Sqrt(Math.Max(1d, allowedVolume / oldVolume))', MATH)
        self.assertIn('PAW XZ volume cap', RUNNER)

    def test_reference_common_factor_cases(self):
        # Independent reference arithmetic, not execution of Unity/C# code.
        for x,y,z,req,ax,az,volume,expected in [
            (1,2,2,2,2,2,9,1.5), (1,2,2,2,1.25,1.5,100,1.25),
            (1,2,2,.25,.5,.4,100,.5), (1,2,2,2,1,2,100,1),
            (1,2,2,2,2,2,4,1), (1,2,2,.75,.75,.75,4,.75)]:
            factor = min(1,max(req,ax,az)) if req<1 else max(1,min(req,ax,az,math.sqrt(max(1,volume/(x*y*z)))))
            self.assertAlmostEqual(factor,expected)
            self.assertAlmostEqual((x*factor)/(z*factor),x/z)

if __name__ == '__main__': unittest.main()
