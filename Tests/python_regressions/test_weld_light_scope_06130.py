"""Source contracts for source-local welded light controls (not Unity execution)."""
from pathlib import Path
import unittest
ROOT=Path(__file__).resolve().parents[2]
E=(ROOT/'PartSculptor/MorphedPartExporter.cs').read_text(encoding='utf-8-sig')
S=(ROOT/'PartSculptor/PartSculptor.cs').read_text(encoding='utf-8-sig')
SCOPE=E.split('static void ScopeWeldColorChanger(',1)[1].split('static void PlanGeneralWeldModules(',1)[0]
PLAN=E.split('static void PlanGeneralWeldModules(',1)[1].split('internal sealed class WeldAnimationGroup',1)[0]
class LightScope(unittest.TestCase):
    def test_original_renderer_filters_and_ownership(self):
        body=E.split('static IEnumerable<Renderer> WeldColorRenderers(',1)[1].split('static void ScopeWeldColorChanger(',1)[0]
        for token in ('WeldColorRendererConfig(source, module)', 'filters.GetValues("includedRenderer")','filters.GetValues("excludedRenderer")','GetComponentsInChildren<Renderer>(false)','r.GetComponentInParent<Part>() == source.Part','!excluded.Contains(r.name)'):
            self.assertIn(token,body)
    def test_single_and_merged_controllers_scoped(self):
        self.assertIn('if (group.Count < 2 && !colorChanger) continue;',PLAN)
        self.assertIn('ScopeWeldColorChanger(definition, group, sources, used)',PLAN)
        self.assertIn('foreach (var entry in group)',SCOPE)
        self.assertIn('definition.AddValue("includedRenderer", name)',SCOPE)
        self.assertIn('definition.RemoveValue("excludedRenderer")',SCOPE)
    def test_rename_colliding_names_and_no_wildcard(self):
        for token in ('ReserveWeldAnimationTransformName(source, name, index, used)', 'WeldExportTransformName(source, renderer.transform)', 'weld_missing_color_renderer','groupSources.Contains(s)','Cannot isolate welded color changer renderer names'):
            self.assertIn(token,SCOPE)
    def test_light_link_and_cast_setting(self):
        self.assertIn('definition.SetValue("castLight", live.castLight.ToString(), true)',E)
        self.assertIn('definition.SetValue("colorChanger", hasLocalColorChanger ? colorChanger : "", true)',E)
        self.assertIn('Cannot weld light with ambiguous linked colorChanger ID',E)
    def test_independent_materials_and_authored_brightness(self):
        self.assertIn('if (weldLightSource || weldColorSource)',E)
        self.assertIn('intensity = controller.brightnessLevels[slot]',E)
        self.assertIn('exportedIntensity=',E)
    def test_switch_state_diagnostics(self):
        for token in ('SampleWeldLightStates();','previous != light.isOn','now + 1.0f','lamp.enabled','lamp.intensity','[weld-light] settled switch'):
            self.assertIn(token,S)
if __name__=='__main__': unittest.main()
