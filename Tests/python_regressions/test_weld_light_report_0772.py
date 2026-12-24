"""Regression contracts for stock bare shader bindings and source-local animation omissions."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2] / "PartSculptor"

def source(name):
    return (ROOT / name).read_text(encoding="utf-8-sig")

class WeldLightReport(unittest.TestCase):
    def test_bare_and_prefixed_material_bindings(self):
        reader = source("MuWriter/MuAnimationReader.cs")
        matcher = source("Welding/Processing/WeldLightAnimationReader.cs")
        self.assertIn('Property.Substring("material.".Length) : Property', reader)
        self.assertIn('curve.Property.StartsWith("_", StringComparison.Ordinal)', reader)
        self.assertIn("MuAnimationReader.MaterialPropertyName(property)", matcher)
        self.assertIn("renderer.sharedMaterial.HasProperty(materialProperty)", matcher)
        self.assertNotIn('!property.StartsWith("material.", StringComparison.Ordinal)', matcher)
        self.assertIn("Property = curve.Property", source("MuWriter/StaticMuWriter.Animations.cs"))
        self.assertIn('binding type " + curve.Type', matcher)

    def test_omission_is_linked_before_return_even_when_warnings_are_disabled(self):
        builder = source("Welding/WeldPlanBuilder.cs")
        processing = builder.split("private static void ProcessModules", 1)[1].split("private static void RecordLightAnimationOmissions", 1)[0]
        self.assertLess(processing.index("RecordLightAnimationOmissions(plan)"), processing.index("if (plan.HasErrors)"))
        linking = builder.split("private static void RecordLightAnimationOmissions", 1)[1].split("private static void UpdateModuleAudit", 1)[0]
        self.assertIn("source.InstanceModules.TryGetValue(module.InstanceKey", linking)
        self.assertIn("source.LightAnimationOmissions.TryGetValue(node", linking)
        self.assertIn("module.Animations.Add(animation)", linking)
        self.assertIn("Plan.Animations.Add(animation)", linking)
        self.assertNotIn("WarnNotice", linking)

    def test_fallback_reason_is_available_even_when_fallback_is_blocked(self):
        plan = source("Welding/Processing/WeldAnimationProcessor.cs").split("private static void PlanWeldAnimations", 1)[1]
        self.assertLess(plan.index("source.LightAnimationOmissions[module] = omitted"), plan.index("if (!WeldRules.AllowMissingLightAnimationFallback"))
        self.assertIn("OmissionReason = lightFallbackReason", plan)
        self.assertIn("ResolvedName = actualName", plan)
        self.assertIn("omitted.NonAnimationFallback = true", plan)

    def test_report_prints_omission_under_module_and_not_only_validation(self):
        report = source("Welding/WeldPlanReport.cs")
        self.assertIn("AppendModuleAnimations(text, module)", report)
        for text in ("Source animationName = ", "Patched animationName = ", "Planned output animationName = ",
                     "(not exported)", "Resolved animationName = ", "Reason = ", "Fallback = non-animation light control"):
            self.assertIn(text, report)
        self.assertIn("animation.OmissionReason", report)

    def test_other_animation_rejections_remain_visible(self):
        builder = source("Welding/WeldPlanBuilder.cs")
        self.assertIn('animation.OmissionReason = "RCS animation has no exportable curves."', builder)
        self.assertIn('animation.OmissionReason = "Animation affects only inactive variant geometry."', builder)
        self.assertIn("animation.OmissionReason = ex.Message", builder)

if __name__ == "__main__":
    unittest.main()
