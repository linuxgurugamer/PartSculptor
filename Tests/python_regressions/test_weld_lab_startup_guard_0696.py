"""Source contracts for the stage-only replacement of the original 0.0.6.96 guard."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
H = (ROOT/'PartSculptor/Welding/Runtime/WeldEngineActivationHook.cs').read_text()
G = H.split('private static bool BeforeForceActivate(',1)[1].split('private static bool IsWelded(',1)[0]

class StageOnlyGuard(unittest.TestCase):
    def test_patch_exact_overload(self):
        for token in ('InstallForceActivateGuard(harmony, methodType, patch)', 'typeof(Part).GetMethod("force_activate"', 'new[] { typeof(bool) }', 'nameof(BeforeForceActivate)', 'patch.Invoke(harmony, new object[] { target, prefix, null, null, null })'):
            self.assertIn(token,H)
    def test_guard_scoped_to_flight_weld_engine_regardless_of_started(self):
        for token in ('!HighLogic.LoadedSceneIsFlight', '__instance == null', '!IsWelded(__instance)', '__instance.Modules != null', 'FindModuleImplementing<ModuleEngines>() != null', 'FindModuleImplementing<ModuleParachute>() != null', 'if (!hasEngine && !hasParachute) return true;'):
            self.assertIn(token,G)
        self.assertNotIn('|| __instance.started',G)
        self.assertNotIn('NE_Science',G)
    def test_exact_stage_scope_or_stack_fallback(self):
        for token in ('if (stageActivationDepth > 0) return true;', 'trace.GetFrames()', 'caller.DeclaringType == typeof(KSP.UI.Screens.StageManager)', 'caller.Name == "ActivateStage") return true;', 'return false;'):
            self.assertIn(token,G)
        self.assertEqual(G.count('return false;'),1)
        self.assertTrue(G.strip().endswith('return false;\n        }'))
    def test_no_ignition_or_replay(self):
        for token in ('.force_activate(', '.Activate(', 'EngineIgnited =', 'StartCoroutine(', 'Invoke('):
            self.assertNotIn(token,G)
        self.assertIn('blocked non-staging force_activate',G)
        self.assertIn('catch (Exception ex)',G)
    def test_stage_context_tracks_actual_method(self):
        for token in ('[ThreadStatic] private static int stageActivationDepth', 'InstallStageContext(harmony, methodType, patch)', 'typeof(KSP.UI.Screens.StageManager).GetMethods(', 'target.Name != "ActivateStage"', 'nameof(BeforeActivateStage)', 'nameof(AfterActivateStage)', 'patch.Invoke(harmony, new object[] { target, prefix, null, null, finalizer })', 'stageActivationDepth++', 'if (__state && stageActivationDepth > 0) stageActivationDepth--', 'return __exception;'):
            self.assertIn(token,H)
    def test_stage_context_uses_exception_safe_state(self):
        self.assertIn('BeforeActivateStage(out bool __state)',H)
        self.assertIn('AfterActivateStage(bool __state, Exception __exception)',H)
        self.assertIn('__state = true;',H)
        self.assertIn('staging context installation failed; using stack fallback',H)

if __name__ == '__main__': unittest.main()
