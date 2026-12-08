"""Source contracts for a targeted passive flight path and bounded diagnostics."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/PartSculptor.cs').read_text(encoding='utf-8-sig')
MAIN = S.split('public partial class ModulePartSculptor', 1)[1]
MARKER = S.split('public class Welded: PartModule', 1)[1].split('public partial class ModulePartSculptor', 1)[0]

class WeldFlight(unittest.TestCase):
    def test_passive_only_untouched_weld_in_flight(self):
        guard = MAIN.split('private bool PassiveFlightWeld',1)[1].split('internal bool NeedsStockServoRecovery',1)[0]
        self.assertIn('UntouchedFlightPart && part != null', guard)
        self.assertIn('part.FindModuleImplementing<Welded>() != null', guard)
        untouched = MAIN.split('private bool UntouchedFlightPart',1)[1].split('private bool PassiveFlightServo',1)[0]
        for condition in ('HighLogic.LoadedSceneIsFlight', '!HasRequestedStretch', '!HasFaceMorph', '!HasProceduralGeometry'):
            self.assertIn(condition, untouched)
    def test_no_geometry_application_in_passive_path(self):
        start = MAIN.split('public override void OnStart(StartState state)',1)[1].split('public override void OnStartFinished',1)[0]
        finish = MAIN.split('public override void OnStartFinished',1)[1].split('private void RestoreFlightProceduralState',1)[0]
        self.assertLess(start.index('if (PassiveFlightWeld)'),start.index('b9Support = B9PartSwitchSupport.Create'))
        self.assertIn('return;',start.split('if (PassiveFlightWeld)',1)[1].split('if (PassiveFlightServo)',1)[0])
        self.assertLess(finish.index('if (PassiveFlightWeld) return;'),finish.index('exponentScaler = new'))
        self.assertLess(finish.index('if (PassiveFlightWeld) return;'),finish.index('Apply(false, false, false'))
        self.assertIn('if (!initialized || model == null) return;', MAIN.split('public void Update()',1)[1])
    def test_diagnostics_read_only_and_bounded(self):
        for token in ('!ScaleDebug.Enabled', 'launchSamples >= 4', 'part.vessel != FlightGlobals.ActiveVessel', 'part.vessel.packed', 'nextLaunchSample = Time.realtimeSinceStartup + 0.75f', 'v.GetSrfVelocity().magnitude', 'v.obt_speed', 'v.situation', 'body.inertiaTensor', 'body.angularVelocity', 'c.attachedRigidbody == body', 'solid + triggers <= 64', 'launchSamples != 1'):
            self.assertIn(token, MARKER)
        for token in ('body.velocity =', 'body.angularVelocity =', 'c.enabled =', 'c.isTrigger =', 'part.transform.position =', 'Physics.SyncTransforms'):
            self.assertNotIn(token, MARKER)
