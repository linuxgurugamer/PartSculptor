"""Source contracts for solid static landing-leg contacts (not a flight simulation)."""
import unittest
from pathlib import Path
from weld_sources import EXPORT_SOURCE, FILES, method as read_method
S = EXPORT_SOURCE

class StaticLandingLegs(unittest.TestCase):
    def test_per_source_state(self):
        self.assertIn('staticLegSpheres.Clear();', S)
        self.assertIn('staticLegFeet.Clear();', S)
        self.assertIn('staticLegWheelColliders.Clear();', S)
        self.assertIn('if (!source.CompoundVisualOnly) PrepareStaticLandingLegs(source.Model);', S)
    def test_foot_before_generic_recovery(self):
        start = S.index('void PrepareExportColliders(Transform model)')
        end = S.index('void WriteObject(', start)
        method = S[start:end]
        self.assertLess(method.index('staticLegFeet.Contains(c)'), method.index('if (!c.enabled)'))
        self.assertIn('exportColliders.Add(c, false);', method)
        self.assertIn('staticLegWheelColliders.Contains(c)', method)
    def test_proxy_record(self):
        self.assertIn('w.Write(SphereRecord); w.Write((byte)0); F(w, proxy.Value); V(w, proxy.Key);', S)
        self.assertIn('staticLegSpheres.TryGetValue(t, out legProxies)', S)
        self.assertIn('"_static_leg_"', S)
    def test_explicit_owned_active_geometry(self):
        method = read_method(FILES['StaticMuWriter.WeldColliders'], 'void PrepareStaticLandingLegs(Transform model)')
        for token in ('part.partInfo.partConfig', '"ModuleWheelBase"', '"LEG"', '"clipObject"', '"wheelColliderTransformName"', 'GetComponentsInChildren<Transform>(false)', 'SupportedCollider(c)', 'WeldEvaTag(c, FindPrefabCollider(part, c)) == null', 'FitWheelColliderToMesh', 'wheels.Length != 1'):
            self.assertIn(token, method)
        self.assertNotIn('AddComponent', method)
    def test_functional_guard_retained(self):
        self.assertIn('ValidateWeldWheelConfig(cfg);', S)
        self.assertIn('throw new InvalidOperationException(WeldWheelError);', S)

if __name__ == '__main__': unittest.main()
