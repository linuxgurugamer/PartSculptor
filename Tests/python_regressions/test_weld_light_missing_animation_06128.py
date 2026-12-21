"""Source regression checks for ModuleLight missing-clip fallback."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE
E = EXPORT_SOURCE
PLAN = E.split('static void PlanWeldAnimations(', 1)[1].split('static void NumberWeldAnimationActions(', 1)[0]
FALLBACK = PLAN.split('if (isLight && bindings.Count == 0)', 1)[1].split('if (bindings.Count == 0)', 1)[0]

class MissingLightAnimation(unittest.TestCase):
    def test_fallback_does_not_require_animation_dim_to_be_false(self):
        self.assertIn('if (isLight && bindings.Count == 0)\n', PLAN)
        self.assertIn('continue;', FALLBACK)
        self.assertIn('if (!WeldRules.AllowMissingLightAnimationFallback(module.GetValue("name")))', FALLBACK)
        self.assertEqual(FALLBACK.count('throw '), 1)
        self.assertNotIn('throw ', FALLBACK.split('// ModuleLight', 1)[1])
        self.assertIn('if (bindings.Count == 0)\n                        throw', PLAN)

    def test_canonical_no_animation_config_and_dimming(self):
        for name in ('animationName', 'useAnimationDim', 'useAutoDim'):
            self.assertIn(f'while (definition.HasValue("{name}")) definition.RemoveValue("{name}");', FALLBACK)
        self.assertIn('definition.AddValue("animationName", "");', FALLBACK)
        self.assertIn('definition.AddValue("useAnimationDim", "False");', FALLBACK)
        self.assertIn('bool autoDim = animationDim || WeldBool(definition, "useAutoDim", false);', FALLBACK)
        self.assertIn('definition.AddValue("useAutoDim", autoDim.ToString());', FALLBACK)

    def test_existing_light_definition_retained_without_fake_clip(self):
        self.assertIn('isLight || isSolar ? source.MergedDefinitions[module] : Copy(module)', PLAN)
        self.assertNotIn('MergedModules.Add', FALLBACK)
        self.assertNotIn('groups.Add', FALLBACK)
        self.assertIn('group.Bindings.AddRange(bindings);', PLAN)
        self.assertIn('definition.AddValue("animationName", group.Name);', PLAN)
        self.assertIn('(IsWeldLightModule(module) || IsWeldNonTrackingSolar(module)) && !string.IsNullOrEmpty(module.GetValue("animationName"))', E)

    def test_diagnostics_explain_fallback(self):
        for term in ('[weld-light] no usable animation', 'configured=', 'resolved=', 'previousAnimationDim=', 'useAnimationDim=False; useAutoDim='):
            self.assertIn(term, FALLBACK)

if __name__ == '__main__': unittest.main()
