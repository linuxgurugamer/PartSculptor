"""Source contracts for missing-animation lens fallback; requires KSP for visual validation."""
from pathlib import Path
import unittest
R=Path(__file__).resolve().parents[2]
from weld_sources import MARKER_SOURCE, EXPORT_SOURCE
E=EXPORT_SOURCE
S=(R/'PartSculptor/PartSculptor.cs').read_text(encoding='utf-8-sig') + MARKER_SOURCE
class WeldLens(unittest.TestCase):
    def test_only_missing_animation_dim_fallback(self):
        self.assertIn('if (animationDim && autoDim) PlanWeldLightEmissionFallback(source, module, definition);',E)
        self.assertIn('source.LightEmissionFallbackIds.Add(id);',E)
    def test_no_arbitrary_or_shared_lens(self):
        for t in ('target != definition.GetValue("lightMeshRendererName")','matches.Length != 1','slots.Length != 1','WeldColorRenderers(source, m).Any(r => r == matches[0])'):
            self.assertIn(t,E)
    def test_metadata_generated_and_canonicalized(self):
        self.assertEqual(E.count('SetWeldLightEmissionFallback(cfg, weldedMarker, sources, removeFunctionality)'),2)
        self.assertIn('public string lightEmissionFallback = "";',S)
        self.assertIn('!ids.Contains(light.moduleID)',S)
    def test_stock_state_and_blink_preserved(self):
        for t in ('!lamp.enabled','!lamp.gameObject.activeInHierarchy','lamp.intensity / full','lamp.color.r * fraction','IsOwnedWeldLightObject(part, lamp)'):
            self.assertIn(t,S)
        b=S.split('private void UpdateWeldLightEmission()',1)[1].split('private readonly Dictionary<ModuleLight, bool>',1)[0]
        self.assertNotIn('lamp.enabled =',b)
        self.assertNotIn('light.isOn =',b)
    def test_scope_and_property_block(self):
        for t in ('controllerCount != 1','renderer.name != light.lightMeshRendererName','lens.GetPropertyBlock(binding.Block, 0)','lens.GetPropertyBlock(binding.Block)','binding.Block.SetColor("_EmissiveColor", emission)','lens.SetPropertyBlock(binding.Block, 0)','UpdateWeldLightEmission();'):
            self.assertIn(t,S)
    def test_diagnostics(self):
        for t in ('; range=','; spotAngle=','; cullingMask=','; forward='): self.assertIn(t,E)
        for t in ('emissive fallback bound','emissive fallback applied',':range=',':mask=',':forward='): self.assertIn(t,S)
if __name__=='__main__':unittest.main()
