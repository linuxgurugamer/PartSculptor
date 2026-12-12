"""Source integration checks, not a Unity/KSP runtime test."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
class SolarRaycast(unittest.TestCase):
    def test_fixed_only_fallback(self):
        self.assertIn('field == "raycastTransformName" && (frozen || string.IsNullOrEmpty(panel.animationName))', S)
        self.assertIn('TryWeldFixedSolarRaycast(source, panel, target, index, used, out alias)', S)
        self.assertIn('definition.SetValue(field, alias, true)', S)
    def test_alias_preserves_reference_pose_and_excludes_inactive_mesh(self):
        self.assertIn('source.Part.FindModelTransform(target)', S)
        self.assertIn('while (parent != null && !parent.gameObject.activeInHierarchy)', S)
        self.assertIn('Position = parent.InverseTransformPoint(binding.position)', S)
        self.assertIn('Rotation = Quaternion.Inverse(parent.rotation) * binding.rotation', S)
        self.assertIn('source.LegacyTransforms.Add(new WeldLegacyTransform { Name = name, Parent = parent', S)
        self.assertIn('WriteLegacyTransforms(w, t)', S)
        self.assertIn('if (child.gameObject.activeInHierarchy && child.GetComponentInParent<Part>() == part)', S)
    def test_missing_binding_not_fabricated(self):
        self.assertIn('[weld-solar] unresolved fixed raycast=', S)
        self.assertIn('active.Length == 1 ? active[0] : candidates.Length == 1 ? candidates[0] : null', S)
        self.assertIn('while (!used.Add(name)) name = stem', S)
if __name__ == '__main__': unittest.main()
