import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/PartSculptor.cs').read_text(encoding='utf-8-sig')

class PassiveFlightServo(unittest.TestCase):
    def test_identity_modifiers_return_zero(self):
        for method in ('Mass', 'Cost'):
            body = S.split('public float GetModule'+method+'(', 1)[1].split('public ModifierChangeWhen',1)[0]
            self.assertIn('if (IgnoreKerbalOrFlag || UntouchedFlightPart) return 0f;', body)
        guard = S.split('private bool UntouchedFlightPart',1)[1].split('private bool PassiveFlightServo',1)[0]
        for condition in ('HighLogic.LoadedSceneIsFlight','!HasRequestedStretch','!HasFaceMorph','!HasProceduralGeometry'):
            self.assertIn(condition, guard)
    def test_passive_servo_skips_startup_writes(self):
        guard = S.split('private bool PassiveFlightServo',1)[1].split('internal bool NeedsStockServoRecovery',1)[0]
        self.assertIn('!NeedsStockServoRecovery',guard)
        startup = S.split('public partial class ModulePartSculptor',1)[1].split('public override void OnStartFinished(',1)[1]
        self.assertLess(startup.index('if (PassiveFlightServo)'), startup.index('exponentScaler = new'))
        self.assertIn('InitializeStockServo();',startup.split('lastBase = BaseFactor;',1)[0])
        self.assertIn('return;',startup.split('lastBase = BaseFactor;',1)[0])
    def test_diagnostics_remain_enabled(self):
        self.assertIn('(initialized || PassiveFlightServo)',S)
        for field in ('baseBodyMass=', 'movingBodyMass=', 'baseGapParentLocal='):
            self.assertIn(field,S)
