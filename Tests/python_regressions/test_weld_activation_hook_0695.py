"""Source contracts only; does not run Harmony or the KSP assembly."""
import unittest
from weld_sources import MARKER_SOURCE
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
H = (ROOT/'PartSculptor/Welding/Runtime/WeldEngineActivationHook.cs').read_text()
S = (ROOT/'PartSculptor/PartSculptor.cs').read_text(encoding='utf-8-sig') + MARKER_SOURCE
P = (ROOT/'PartSculptor/PartSculptor.csproj').read_text()

class ActivationHook(unittest.TestCase):
    def test_installed_before_flight_and_optional(self):
        for token in ('Startup.MainMenu', 'HarmonyLib.Harmony', 'HarmonyLib.HarmonyMethod', 'activation hook unavailable', 'GetMethod("Activate", Type.EmptyTypes)', 'patch.Invoke(harmony, new object[] { target, prefix, null, null, finalizer })'):
            self.assertIn(token, H)
        self.assertIn('Compile Include="Welding\\Runtime\\WeldEngineActivationHook.cs"', P)
        self.assertNotIn('using HarmonyLib;', H)
    def test_exact_welded_instance(self):
        prefix = H.split('private static void BeforeActivate(',1)[1].split('private static Exception AfterActivate(',1)[0]
        for token in ('!IsWelded(__instance.part)', 'BindActivationEvent(__instance, "shutdownEvent", "Shutdown")', 'BindActivationEvent(__instance, "activateEvent", "Activate")', 'StackTrace(1, false)'):
            self.assertIn(token,prefix)
        self.assertIn('FindModuleImplementing<Welded>()',H)
        self.assertIn('cfg.GetNodes("MODULE")', H)
        self.assertNotIn('EngineIgnited =', prefix)
        self.assertNotIn('.Activate()', prefix)
    def test_exceptions_not_suppressed(self):
        finalizer = H.split('private static Exception AfterActivate(',1)[1]
        self.assertIn('if (__exception == null) return null;',finalizer)
        self.assertIn('return __exception;', finalizer)
        self.assertIn('Activate exception', finalizer)
        self.assertIn('Identity(__instance)', finalizer)
        self.assertNotIn('if (!IsWelded', finalizer)
    def test_correlatable_startup_and_hook(self):
        for token in ('engine.GetInstanceID()', 'part.GetInstanceID()', 'part.started', 'CacheState(__instance, "shutdownEvent")'):
            self.assertIn(token,H)
        for token in ('partInstance=', 'engineInstance=', 'BindWeldEngineEvent(engine, fieldName, eventName);'):
            self.assertIn(token,S)
if __name__ == '__main__': unittest.main()
