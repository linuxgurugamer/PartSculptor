"""Source regression checks for the missing/unsupported light-clip fallback."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2] / "PartSculptor"
E = (ROOT / "Welding/Processing/WeldAnimationProcessor.cs").read_text()
PLAN = E.split("private static void PlanWeldAnimations(", 1)[1].split("private static void NumberWeldAnimationActions(", 1)[0]
CONDITION = "if (isLight && !lightReader.TryPrepare(source, bindings, actualName, out lightFallbackReason))"
FALLBACK = PLAN.split(CONDITION, 1)[1].split("if (isLight)", 1)[0]

class MissingLightAnimation(unittest.TestCase):
    def test_fallback_does_not_require_animation_dim_to_be_false(self):
        self.assertIn(CONDITION, PLAN)
        self.assertIn("continue;", FALLBACK)
        self.assertIn('if (!WeldRules.AllowMissingLightAnimationFallback(module.GetValue("name")))', FALLBACK)
        self.assertEqual(FALLBACK.count("throw "), 1)

    def test_canonical_no_animation_config_and_dimming(self):
        for name in ("animationName", "useAnimationDim", "useAutoDim"):
            self.assertIn(f'while (definition.HasValue("{name}"))', FALLBACK)
            self.assertIn(f'definition.RemoveValue("{name}");', FALLBACK)
        self.assertIn('definition.AddValue("animationName", "");', FALLBACK)
        self.assertIn('definition.AddValue("useAnimationDim", "False");', FALLBACK)
        self.assertIn('bool autoDim = animationDim || WeldBool(definition, "useAutoDim", false);', FALLBACK)
        self.assertIn('definition.AddValue("useAutoDim", autoDim.ToString());', FALLBACK)

    def test_existing_light_definition_retained_without_fake_clip(self):
        self.assertIn("isLight || isSolar ? source.MergedDefinitions[module] : Copy(module)", PLAN)
        self.assertNotIn("MergedModules.Add", FALLBACK)
        self.assertNotIn("groups.Add", FALLBACK)
        self.assertIn("group.Bindings.AddRange(bindings);", PLAN)
        self.assertIn('definition.AddValue("animationName", group.Name);', PLAN)

    def test_diagnostics_explain_fallback(self):
        for term in ("[weld-light] no usable authored animation", "configured=", "resolved=",
                     "reason=", "previousAnimationDim=", "useAnimationDim=False; useAutoDim="):
            self.assertIn(term, FALLBACK)
        self.assertIn("source.LightAnimationOmissions[module] = omitted", FALLBACK)
        self.assertIn("OmissionReason = lightFallbackReason", FALLBACK)

if __name__ == "__main__":
    unittest.main()
