"""Static contracts; actual parachute deployment requires KSP and is unsupported."""
import unittest
from pathlib import Path
R=Path(__file__).resolve().parents[2]
from weld_sources import MARKER_SOURCE, EXPORT_SOURCE
E=EXPORT_SOURCE
S=(R/'PartSculptor/PartSculptor.cs').read_text(encoding='utf-8-sig') + MARKER_SOURCE
H=(R/'PartSculptor/Welding/Runtime/WeldEngineActivationHook.cs').read_text()
class WeldParachuteStart(unittest.TestCase):
    def test_functional_weld_rejected(self):
        for name in ('ModuleParachute','RealChuteModule','RealChuteFAR'):
            self.assertIn('type == "'+name+'"', E)
        self.assertIn('!removeFunctionality && result.Any(source => HasWeldParachute(source.Part)', E)
        self.assertIn('!removeWeldFunctionality && effectiveSelection.Any(WeldedPartExporter.HasWeldParachute)', E)
        self.assertIn('weldEngineError == null && !parachuteError', E)
    def test_preview_and_final_config_validated(self):
        self.assertIn('ValidateWeldParachuteConfig(previewText);', E)
        self.assertIn('ValidateWeldParachuteConfig(configText);', E)
        self.assertIn('m.GetValues("name").Any(IsWeldParachuteModule)', E)
    def test_existing_weld_diagnostics(self):
        for token in ('0x1de - 64','typeof(ModuleParachute).GetMethod("OnStart"', 'GetComponentsInChildren<Animation>(true)', 'GetComponentsInChildren<Transform>(true)', 'animation.GetClip(value)', 'null field=', 'LogWeldParachuteStartup("marker OnLoad")','LogWeldParachuteStartup("marker OnStart")'):
            self.assertIn(token,S)
    def test_actual_onstart_hook_preserves_exception(self):
        self.assertIn('InstallParachuteDiagnostics(harmony, methodType, patch);', H)
        self.assertIn('private static void BeforeParachuteStart', H)
        finalizer=H.split('private static Exception AfterParachuteStart',1)[1].split('private static void InstallStageContext',1)[0]
        self.assertIn('IsWelded(__instance.part)',finalizer)
        self.assertIn('return __exception;',finalizer)
    def test_activation_protection_unchanged(self):
        self.assertIn('FindModuleImplementing<ModuleParachute>()',H)
        self.assertIn('stageActivationDepth > 0',H)
        self.assertIn('blocked non-staging force_activate',H)
if __name__=='__main__': unittest.main()
