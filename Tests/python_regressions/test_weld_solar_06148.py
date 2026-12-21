"""Static integration checks; native KSP execution is not covered."""
import unittest
from pathlib import Path
from weld_sources import EXPORT_SOURCE
S=EXPORT_SOURCE
class SolarWeld(unittest.TestCase):
    def test_explicit_false_and_live_guard(self):
        self.assertIn('tracking.Length == 1 && bool.TryParse(tracking[0], out value) && !value', S)
        self.assertIn('panel.GetType() == typeof(ModuleDeployableSolarPanel)', S)
        self.assertIn('(!panel.isTracking || (freezeSolar && CanFreezeWeldSolar(panel)))', S)
        self.assertIn('Any(IsUnsupportedWeldDeployable)', S)
    def test_independent_bindings(self):
        self.assertIn('PlanWeldSolarPanels(result, removeFunctionality, freezeSolar);', S)
        self.assertIn('ReserveWeldAnimationTransformName(source, target, index, used)', S)
        self.assertIn('value.name.Equals("pivotName", StringComparison.OrdinalIgnoreCase)', S)
        self.assertIn('if (IsWeldLightModule(module) || IsWeldNonTrackingSolar(module) || IsWeldControlSurface(module)) continue;', S)
        self.assertIn('source.MergedDefinitions.Add(module, definition);', S)
    def test_fixed_and_animated_paths(self):
        self.assertIn('if (isSolar && string.IsNullOrEmpty(originalName)) continue;', S)
        self.assertIn('ResolveWeldAnimationBindings(source, animationConfig, out actualName)', S)
        self.assertIn('Weld solar panel bindings were changed in the config preview', S)
if __name__ == '__main__': unittest.main()
