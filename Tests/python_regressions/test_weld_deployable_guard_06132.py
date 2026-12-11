"""Source integration contracts; KSP drag-cube generation requires in-game testing."""
import unittest
from pathlib import Path
R=Path(__file__).resolve().parents[2]
E=(R/'PartSculptor/MorphedPartExporter.cs').read_text()
L=(R/'PartSculptor/WeldedRuntimeLoader.cs').read_text()
class DeployableGuard(unittest.TestCase):
    def test_live_and_config_detection(self):
        for token in ('type.StartsWith("ModuleDeployable", StringComparison.Ordinal)', 'module is ModuleDeployablePart', 'typeof(ModuleDeployablePart).IsAssignableFrom(candidate)', 'm.GetValues("name").Any(IsWeldDeployableModule)'):
            self.assertIn(token,E)
    def test_ui_functional_only(self):
        self.assertIn('!removeWeldFunctionality && effectiveSelection.Any(MorphedPartExporter.HasWeldDeployable)',E)
        self.assertIn('!parachuteError && !deployableError && !hatchError',E)
    def test_prepare_checks_both_config_sources_before_planning(self):
        self.assertIn('!removeFunctionality && result.Any(source => HasWeldDeployable(source.Part) ||',E)
        a=E.index('!removeFunctionality && result.Any(source => HasWeldDeployable(source.Part) ||')
        self.assertIn('WeldConfigModules(source.Config).Any(m => m.GetValues("name").Any(IsWeldDeployableModule))',E[a:a+450])
        self.assertLess(a,E.index('PlanWeldAnimations(result, removeFunctionality);',a))
    def test_edited_preview_and_final_validated(self):
        self.assertIn('ValidateWeldDeployableConfig(previewText);',E)
        self.assertIn('ValidateWeldDeployableConfig(configText);',E)
        self.assertIn('throw new InvalidOperationException(WeldDeployableError);',E)
    def test_runtime_preflight_before_compilation(self):
        a=L.index('MorphedPartExporter.ValidateWeldDeployableConfig(config);')
        self.assertLess(a,L.index('yield return RegisterTextures(url, destination);',a))
        self.assertLess(a,L.index('compile.Invoke(loader',a))
    def test_docs_disclose_no_solar_generation(self):
        self.assertIn('no working deployment or solar generation',E)
        for p in ('README.md','GameData/PartSculptor/README.md'):
            self.assertIn('fixed or deployable solar panels',(R/p).read_text())
if __name__=='__main__': unittest.main()
