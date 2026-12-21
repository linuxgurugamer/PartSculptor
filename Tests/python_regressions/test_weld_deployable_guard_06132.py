"""Source integration contracts; KSP drag-cube generation requires in-game testing."""
import unittest
from pathlib import Path
R=Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE
E=EXPORT_SOURCE
L=(R/'PartSculptor/Welding/Runtime/WeldedRuntimeLoader.cs').read_text()
class DeployableGuard(unittest.TestCase):
    def test_live_and_config_detection(self):
        for token in ('UnsupportedLiveDeployable(module, freezeSolar)', 'handler == "Deployable" || handler == "SolarPanel"', 'WeldRules.Controller(module)', 'module.GetValues("name").Any(IsWeldDeployableModule) && !IsWeldNonTrackingSolar(module)'):
            self.assertIn(token,E)
    def test_ui_functional_only(self):
        self.assertIn('!session.RemoveFunctionality && effectiveSelection.Any(p => WeldedPartExporter.HasWeldDeployable(p, session.FreezeSolarPanels, WeldExclusions))',E)
        self.assertIn('RecordDiagnostic("red:deployable"', E)
        self.assertIn('acknowledged && draft.CanExport', E)
    def test_prepare_checks_both_config_sources_before_planning(self):
        self.assertIn('!removeFunctionality && result.Any(source => HasWeldDeployable(source.Part, freezeSolar, ignoredInstances) ||',E)
        a=E.index('!removeFunctionality && result.Any(source => HasWeldDeployable(source.Part, freezeSolar, ignoredInstances) ||')
        self.assertIn('WeldConfigModules(source.Config).Any(IsUnsupportedWeldDeployable)',E[a:a+450])
        self.assertLess(a,E.index('PlanWeldAnimations(result, removeFunctionality);',a))
    def test_edited_preview_and_final_validated(self):
        self.assertIn('ValidateWeldDeployableConfig(previewText);',E)
        self.assertIn('ValidateWeldDeployableConfig(configText);',E)
        self.assertIn('throw new InvalidOperationException(WeldDeployableError);',E)
    def test_runtime_preflight_before_compilation(self):
        a=L.index('WeldedPartExporter.ValidateWeldDeployableConfig(config);')
        self.assertLess(a,L.index('yield return RegisterTextures(url, destination);',a))
        self.assertLess(a,L.index('compile.Invoke(loader',a))
    def test_docs_disclose_no_solar_generation(self):
        self.assertIn('no working deployment or solar generation',E)
        for p in ('README.md','GameData/PartSculptor/README.md'):
            self.assertIn('Tracking solar panels remain excluded',(R/p).read_text())
if __name__=='__main__': unittest.main()
