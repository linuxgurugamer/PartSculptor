"""Source contracts for functional light exports; Unity/KSP integration is manual."""
import unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE
E=EXPORT_SOURCE
L=(ROOT/'PartSculptor/Welding/Runtime/WeldedRuntimeLoader.cs').read_text(encoding='utf-8-sig')
S=(ROOT/'PartSculptor/PartSculptor.cs').read_text(encoding='utf-8-sig')
class WeldLight(unittest.TestCase):
    def test_native_light_record_and_editor_disabled_lights(self):
        self.assertIn('LightRecord = 23',E)
        writer=E.split('void WriteWeldLight(',1)[1].split('void WriteBakedSkin(',1)[0]
        for text in ('w.Write(LightRecord); w.Write((int)light.type);','F(w, intensity); F(w, light.range);','V4(w, new Vector4(c.r, c.g, c.b, c.a));','w.Write(unchecked((uint)light.cullingMask)); F(w, light.spotAngle);','FaceMorphSupport.PrefabTransform(part, light.transform)'):
            self.assertIn(text,writer)
        self.assertIn('if (light != null) WriteWeldLight(w, light);',E)
        self.assertIn('weldLightSource = !removeIVA && source.MergedDefinitions.Keys.Any(WeldedPartExporter.IsWeldLightModule);',E)
    def test_live_clip_and_registered_state_resolution(self):
        lookup=E.split('static List<WeldAnimationBinding> ResolveWeldAnimationBindings(',1)[1].split('static void PlanWeldAnimations(',1)[0]
        for text in ('actualName = light.animationName','registered.Contains(actualName)','state.clip == binding.Clip','actualName = keys.First()'):
            self.assertIn(text,lookup)
        self.assertIn('Where(m => IsWeldAnimationController(m) || IsWeldNonTrackingSolar(m) || IsWeldAnimationGroup(m))',E)
        self.assertIn('if (IsWeldLightModule(module) || IsWeldNonTrackingSolar(module) || IsWeldControlSurface(module)) continue;',E)
    def test_nonanimated_light_no_missing_clip(self):
        plan=E.split('static void PlanWeldAnimations(',1)[1].split('static void NumberWeldAnimationActions(',1)[0]
        self.assertIn('isLight && bindings.Count == 0',plan)
        self.assertIn('definition.AddValue("animationName", "");',plan)
        self.assertIn('if (bindings.Count == 0)\n                        throw',plan)
        self.assertIn('definition.AddValue("animationName", group.Name);',plan)
    def test_named_light_references_remapped(self):
        plan=E.split('static void PlanWeldAnimationPathNames(',1)[1].split('static void ReserveWeldAnimationTransformName(',1)[0]
        remap=E.split('static void RemapWeldTransformReferences(',1)[1].split('static bool WeldBool(',1)[0]
        for field in ('lightName','lightMeshRendererName','flareRendererName'):
            self.assertIn('"'+field+'"',plan); self.assertIn('"'+field+'"',remap)
        self.assertIn('definition.GetNodes("LIGHT")',plan)
        self.assertIn('ReserveWeldAnimationTransformName(source, target, index, used)',plan)
        self.assertIn('weld_missing_light_',plan)
    def test_light_animation_sampling_isolated(self):
        sample=E.split('static void PrepareWeldLightSamples(',1)[1].split('static void ResetWeldSamplePose(',1)[0]
        for text in ('node.Sample.gameObject.AddComponent<Light>()','new Material(node.SourceRenderer.sharedMaterial)','"m_Intensity", 2','"m_Color." + c, 2','"material." + prop + "." + c, 1'):
            self.assertIn(text,sample)
        self.assertIn('if (sampleLight) PrepareWeldLightSamples(nodes);',E)
        self.assertIn('BindingType = channel.BindingType',E)
        self.assertIn('w.Write(curve.BindingType);',E)
        self.assertIn('UnityEngine.Object.DestroyImmediate(node.SampleMaterial);',E)
    def test_loaded_bindings_and_diagnostics(self):
        self.assertIn('modules.Where(HasWeldAnimationName)',E)
        self.assertIn('SelectMany(WeldedPartExporter.WeldConfiguredAnimationNames)',L)
        self.assertIn('if (!string.IsNullOrEmpty(light.animationName)) names.Add(light.animationName);',S)
        self.assertIn('boundLights=',S)
if __name__=='__main__': unittest.main()
