"""Regression for distinct authored and configured spotLight2_v2 renderers.

The original model's body and named 32-vertex lens share material 0. The
weld gives them different material indices but the retained animation only
targets the body. Verify the targeted companion refresh contracts without KSP.
"""
from pathlib import Path
import unittest

ROOT = Path(__file__).resolve().parents[2] / "PartSculptor"
S = (ROOT / "PartSculptor.cs").read_text()
MATERIAL = S.split("private static bool SameWeldLightEmissionMaterial(", 1)[1].split("private bool WeldLightLensHasColorChanger(", 1)[0]
COLORS = S.split("private bool WeldLightLensHasColorChanger(", 1)[1].split("private void BindWeldLightCompanion(", 1)[0]
COMPANION = S.split("private void BindWeldLightCompanion(", 1)[1].split("private void InitializeWeldLightEmission()", 1)[0]
INIT = S.split("private void InitializeWeldLightEmission()", 1)[1].split("private void UpdateWeldLightEmission()", 1)[0]
UPDATE = S.split("private void UpdateWeldLightEmission()", 1)[1].split("private void LateUpdate()", 1)[0]

class WeldLightCompanion(unittest.TestCase):
    def test_verified_authored_path_is_required(self):
        self.assertIn("if (refreshAuthored)\n                    BindWeldLightCompanion(light, lens, targetPath, refreshTargets);", INIT)
        self.assertIn("MatchesWeldLightPath(Authored.transform, AuthoredPath)", COMPANION)
        self.assertIn('AuthoredPath[0].StartsWith("welded_part_", StringComparison.Ordinal)', COMPANION)
        self.assertIn("for (int i = 1; i < AuthoredPath.Length; i++)\n                wrapper = wrapper.parent;", COMPANION)

    def test_named_lens_must_be_unique_and_local(self):
        for token in ("Authored.name == Light.lightMeshRendererName",
                      "wrapper.GetComponentsInChildren<MeshRenderer>(true)",
                      "IsOwnedWeldLightObject(part, renderer)",
                      "renderer.name != Light.lightMeshRendererName",
                      "count != 1", "named == Authored", "slots.Length != 1"):
            self.assertIn(token, COMPANION)

    def test_material_identity_is_not_required_but_emissive_surface_must_match(self):
        self.assertIn("SameWeldLightEmissionMaterial(Authored.sharedMaterial, slots[0])", COMPANION)
        for token in ("Authored.shader != Companion.shader",
                      'Authored.HasProperty("_EmissiveColor")',
                      'Companion.HasProperty("_EmissiveColor")',
                      'texture != null && texture == Companion.GetTexture("_Emissive")',
                      'Authored.GetTextureScale("_Emissive") == Companion.GetTextureScale("_Emissive")',
                      'Authored.GetTextureOffset("_Emissive") == Companion.GetTextureOffset("_Emissive")'):
            self.assertIn(token, MATERIAL)
        self.assertNotIn("Authored == Companion", MATERIAL)

    def test_other_controllers_are_not_overwritten(self):
        for token in ("other != Light", "other.moduleID == Light.moduleID",
                      "other.lightMeshRendererName == named.name",
                      "MatchesWeldLightPath(named.transform, otherPath)",
                      "WeldLightLensHasColorChanger(named)"):
            self.assertIn(token, COMPANION)
        for token in ('GetValues("includedRenderer")', 'GetValues("excludedRenderer")',
                      "if (config == null)\n                return true;",
                      "Array.IndexOf(included, Lens.name)", "Array.IndexOf(excluded, Lens.name)"):
            self.assertIn(token, COLORS)

    def test_separate_lens_refresh_does_not_depend_on_highlight(self):
        self.assertIn("Controller = Light, Renderer = named, RefreshCompanionLens = true", COMPANION)
        self.assertNotIn("RefreshAuthoredEmission = true", COMPANION)
        self.assertIn("binding.RefreshAuthoredEmission && binding.Block.isEmpty && !part.HighlightActive", UPDATE)
        self.assertIn('binding.Block.SetColor("_EmissiveColor", emission)', UPDATE)
        self.assertIn('named lens companion applied', UPDATE)
        self.assertNotIn("lamp.enabled =", UPDATE)
        self.assertNotIn("light.isOn =", UPDATE)
        self.assertNotIn("SetHighlight(", UPDATE)
        self.assertNotIn(".SampleAnimation(", UPDATE)

if __name__ == "__main__":
    unittest.main()
