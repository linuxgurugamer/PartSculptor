"""Source integration checks: actual native MU loading requires KSP/Unity."""
from pathlib import Path
import unittest
R = Path(__file__).resolve().parents[2] / 'PartSculptor'
from weld_sources import EXPORT_SOURCE
S = EXPORT_SOURCE
L = (R / 'Welding/Runtime/WeldedRuntimeLoader.cs').read_text()
M = (R / 'PartSculptor.cs').read_text()
PLAN = S.split('static void PlanWeldAnimations(',1)[1].split('static void PlanWeldCargoBays(',1)[0]
CHECK = S.split('internal static bool CheckWeldLoadedAnimationNames(',1)[1].split('static void PlanDuplicateEngineModules(',1)[0]
class WeldAnimationNames(unittest.TestCase):
    def test_registered_state_key_preferred(self):
        self.assertIn('if (!string.IsNullOrEmpty(state.name)) actualName = state.name;', S)
        self.assertIn('Name = actualName,', PLAN)
    def test_only_rename_conflicts_or_unsafe_names(self):
        self.assertIn('if (safe && nameCounts[name] == 1)', PLAN)
        self.assertIn('while (reservedNames.Contains(name) || !usedNames.Add(name))', PLAN)
        self.assertIn('group.Name = name;', PLAN)
    def test_one_canonical_name_for_config_and_mu(self):
        self.assertIn('while (definition.HasValue("animationName")) definition.RemoveValue("animationName");', PLAN)
        self.assertIn('definition.AddValue("animationName", group.Name)', PLAN)
        self.assertIn('copy.AddValue("animationName", animationGroup.Name)', S)
        self.assertIn('w.Write(group.Name);', S)
        self.assertIn('m.GetValues("animationName").Length != 1', S)
    def test_native_state_names_checked_before_compile(self):
        self.assertIn('counts[state.name] = count + 1;', CHECK)
        self.assertIn('if (count != 1) valid = false;', CHECK)
        self.assertIn('GetComponentsInChildren<Animation>(true)', CHECK)
        self.assertLess(L.index('CheckWeldLoadedAnimationNames(loadedModel'), L.index('var work = compile.Invoke'))
    def test_normal_part_startup_logs_actual_names(self):
        self.assertIn('names.Add(animation.animationName)', M)
        self.assertIn('"part OnStartFinished " + part.name, part', M)
        self.assertIn('if (t != owner.transform) continue;', CHECK)
if __name__ == '__main__': unittest.main()
