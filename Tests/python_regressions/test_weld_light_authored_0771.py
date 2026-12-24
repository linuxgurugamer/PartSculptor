"""Integration checks for the managed authored-light route, not native Unity sampling."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2] / "PartSculptor"

def source(name):
    return (ROOT / name).read_text(encoding="utf-8-sig")

class AuthoredLightAnimation(unittest.TestCase):
    def test_light_fallback_is_conditional(self):
        plan = source("Welding/Processing/WeldAnimationProcessor.cs").split("private static void PlanWeldAnimations", 1)[1]
        self.assertIn("if (isLight && !lightReader.TryPrepare(source, bindings, actualName, out lightFallbackReason))", plan)
        self.assertIn('definition.AddValue("animationName", group.Name)', plan)
        self.assertIn("LightAnimationOmissions[module]", plan)

    def test_no_native_sample_for_lights(self):
        writer = source("MuWriter/StaticMuWriter.Animations.cs")
        sampler = writer.split("internal static List<WeldSampleCurve> SampleWeldGroup", 1)[1]
        self.assertLess(sampler.index("return ReadWeldLightGroup"), sampler.index("SampleWeldAnimation(binding"))
        reader = source("Welding/Processing/WeldLightAnimationReader.cs")
        self.assertNotIn(".SampleAnimation(", reader)
        self.assertIn("matches.Count != 1", reader)
        self.assertIn("Source.Part.partInfo.partConfig", reader)

    def test_exact_keys_on_remapped_output_path(self):
        writer = source("MuWriter/StaticMuWriter.Animations.cs").split("private static List<WeldSampleCurve> ReadWeldLightGroup", 1)[1]
        self.assertIn("WeldCurveTarget(binding.Source, item.Target)", writer)
        self.assertIn("WeldAnimationPath(binding.Source, item.Target", writer)
        self.assertIn("Times = curve.Times, Values = curve.Values", writer)
        for field in ("InTangents", "OutTangents", "TangentModes"):
            self.assertIn("w.Write(curve." + field + "[i])", writer)

    def test_new_files_in_project_and_diagnostic(self):
        project = source("PartSculptor.csproj")
        self.assertIn(r'MuWriter\MuAnimationReader.cs', project)
        self.assertIn(r'Welding\Processing\WeldLightAnimationReader.cs', project)
        self.assertIn('"LIGHTANIM001"', source("Welding/WeldPlanBuilder.cs"))
        self.assertIn("matching[0].GetValue(\"animationName\") != group.Name", source("Welding/Processing/WeldValidator.cs"))

if __name__ == "__main__":
    unittest.main()
