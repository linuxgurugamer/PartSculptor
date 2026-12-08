"""Source contracts; actual Harmony patch and science lifecycle require KSP."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
H = (ROOT/'PartSculptor/WeldEngineActivationHook.cs').read_text()
G = H.split('private static bool BeforeForceActivate(',1)[1].split('private static bool IsWelded(',1)[0]

class LabGuard(unittest.TestCase):
    def test_patch_exact_overload(self):
        for token in ('InstallLabStartupGuard(harmony, methodType, patch)', 'typeof(Part).GetMethod("force_activate"', 'new[] { typeof(bool) }', 'nameof(BeforeForceActivate)', 'patch.Invoke(harmony, new object[] { target, prefix, null, null, null })'):
            self.assertIn(token,H)
    def test_guard_scoped_to_unstarted_flight_weld_engine(self):
        for token in ('!HighLogic.LoadedSceneIsFlight', '__instance == null', '__instance.started', '!IsWelded(__instance)', '__instance.Modules == null', 'FindModuleImplementing<ModuleEngines>() == null'):
            self.assertIn(token,G)
    def test_only_exact_lab_startup_caller(self):
        for token in ('StackTrace(false).GetFrames()', 'caller.DeclaringType.FullName != "NE_Science.Lab"', 'caller.Name != "OnStart"', 'return false;', 'return true;'):
            self.assertIn(token,G)
        self.assertEqual(G.count('return false;'),1)
    def test_no_ignition_or_replay(self):
        for token in ('.force_activate(', '.Activate(', 'EngineIgnited =', 'StartCoroutine(', 'Invoke('):
            self.assertNotIn(token,G)
        self.assertIn('blocked NE_Science.Lab.OnStart force_activate',G)
        self.assertIn('catch (Exception ex)',G)

if __name__ == '__main__': unittest.main()
