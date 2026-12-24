"""Check scoped runtime lens refresh and canonical export metadata.
Actual Unity renderer/highlight interaction needs an in-game regression.
"""
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2] / "PartSculptor"
RUNTIME = (ROOT / "PartSculptor.cs").read_text()
PLANNER = (ROOT / "Welding/Processing/WeldAnimationProcessor.cs").read_text()
CONFIG = (ROOT / "Welding/Processing/WeldConfigWriter.cs").read_text()
REFRESH = PLANNER.split("private static bool SetWeldAnimatedLightEmissionRefresh", 1)[1].split("// ModuleAnimationGroup", 1)[0]
UPDATE = RUNTIME.split("private void UpdateWeldLightEmission()", 1)[1].split("private void LateUpdate()", 1)[0]

class LensHighlight(unittest.TestCase):
    def test_only_verified_authored_targets(self):
        for token in ('b.Curve.Type == 1', 'MaterialPropertyName(b.Curve.Property) == "_EmissiveColor"',
                      'targets.Length != 1', 'mapping.Include', 'mapping.OutputPath',
                      'WeldColorRenderers(source, m).Any(r => r == renderer)',
                      'entries.Values.Count(p => p == e.Value) == 1'):
            self.assertIn(token, REFRESH)

    def test_final_config_controls_eligibility(self):
        for token in ('!RemoveFunctionality', 'final.Length != 1',
                      'final[0].GetValue("animationName") != group.Name',
                      'WeldBool(final[0], "useAnimationDim", false)',
                      'WeldBool(final[0], "castLight", true)',
                      'final[0].GetValue("colorChanger")', 'Marker.RemoveValue("lightEmissionRefresh")'):
            self.assertIn(token, REFRESH)
        self.assertEqual(CONFIG.count("SetWeldAnimatedLightEmissionRefresh(cfg, weldedMarker, sources, removeFunctionality)"), 2)

    def test_runtime_matches_exact_path_and_part(self):
        for token in ('Convert.FromBase64String', 'MatchesWeldLightPath(renderer.transform, targetPath)',
                      'IsOwnedWeldLightObject(part, renderer)', 'controllerCount != 1',
                      'slots.Length != 1', 'MatchesWeldLightPath(lens.transform, otherPath)'):
            self.assertIn(token, RUNTIME)

    def test_never_changes_actual_lamp_state_or_native_animation(self):
        for token in ('!lamp.enabled', 'lamp.intensity / full', 'lamp.color.r * fraction',
                      'light.lights.Count == 0'):
            self.assertIn(token, UPDATE)
        for token in ('lamp.enabled =', 'light.isOn =', 'lamp.intensity =', '.SampleAnimation(',
                      'SetHighlight(', 'SetHighlightColor(', 'lens.material'):
            self.assertNotIn(token, UPDATE)

    def test_refreshes_stale_overrides_even_after_highlight(self):
        self.assertIn("binding.RefreshAuthoredEmission && binding.Block.isEmpty && !part.HighlightActive", UPDATE)
        self.assertIn('lens.GetPropertyBlock(binding.Block, 0)', UPDATE)
        self.assertIn('lens.GetPropertyBlock(binding.Block)', UPDATE)
        self.assertIn('binding.Block.SetColor("_EmissiveColor", emission)', UPDATE)
        self.assertIn('lens.SetPropertyBlock(binding.Block, 0)', UPDATE)
        self.assertIn('lens.SetPropertyBlock(binding.Block)', UPDATE)
        self.assertNotIn('binding.Block.Clear()', UPDATE)
        self.assertIn('authored emissive refresh applied', UPDATE)

if __name__ == "__main__":
    unittest.main()
