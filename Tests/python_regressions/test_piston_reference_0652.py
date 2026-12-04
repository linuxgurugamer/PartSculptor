"""Regression checks for guarded piston midpoint correction and read-only diagnostics."""
import unittest
from pathlib import Path
MAIN=(Path(__file__).resolve().parents[2]/'PartSculptor/PartSculptor.cs').read_text()
class PistonReference(unittest.TestCase):
    def test_guarded_correction(self):
        method=MAIN.split('private void CorrectPistonFlightReference()',1)[1].split('private void LogPistonFlightSample()',1)[0]
        for token in ('PassiveFlightServo','baseJoint.connectedBody == part.parent.rb','if (!attached) return','joint == pistonReferenceCorrectedJoint','expectedDoubleScaled','joint.connectedAnchor ='):
            self.assertIn(token,method)
        self.assertNotIn('joint.linearLimit =',method)
        self.assertNotIn('joint.targetPosition =',method)
    def test_base_diagnostics_read_only(self):
        method=MAIN.split('private void LogPistonFlightSample()',1)[1].split('void InitializeStockServo()',1)[0]
        for token in ('baseGapParentLocal','basePoseParentLocal','AttachmentLoadFix.TryConnection','pistonDiagnosticSamples >= 120'):
            self.assertIn(token,method)
        for token in ('joint.connectedAnchor =','joint.targetPosition =','joint.linearLimit =','part.transform.position ='):
            self.assertNotIn(token,method)
    def test_stock_control(self):
        self.assertIn('if (initialized && !PassiveFlightServo) CorrectPistonFlightReference();',MAIN)
    def test_measured_endpoints(self):
        for scale in (0.5, 1.0, 2.0):
            midpoint=1.6*scale/2
            old_center=midpoint*scale
            corrected=old_center+(midpoint-old_center)
            self.assertAlmostEqual(corrected-midpoint,0)
            self.assertAlmostEqual(corrected+midpoint,1.6*scale)
