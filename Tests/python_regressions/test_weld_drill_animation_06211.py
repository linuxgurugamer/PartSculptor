"""Static integration contracts; actual clip sampling and playback require Unity/KSP."""
import unittest
from pathlib import Path
R = Path(__file__).resolve().parents[2] / 'PartSculptor'
from weld_sources import EXPORT_SOURCE
S = EXPORT_SOURCE
L = (R / 'Welding/Runtime/WeldedRuntimeLoader.cs').read_text(encoding='utf-8-sig')
M = (R / 'PartSculptor.cs').read_text(encoding='utf-8-sig')
P = S.split('static void PlanWeldGroupAnimations(',1)[1].split('static void NumberWeldAnimationActions(',1)[0]
class DrillAnimation(unittest.TestCase):
    def test_two_fields_share_global_allocator(self):
        for t in ('{ "deployAnimationName", "activeAnimationName" }', 'foreach (string field in WeldGroupAnimationFields)', 'ResolveWeldAnimationBindings(source, effective, out actualName, field)', 'ConfigField = field', 'PlanWeldGroupAnimations(source, module, groups, localNames, resolvedNames)', 'groups.GroupBy(g => g.Name, StringComparer.Ordinal)', 'definition.AddValue(group.ConfigField, group.Name)', 'w.Write(group.Name);'):
            self.assertIn(t, S)
    def test_controllers_not_merged_and_static_unchanged(self):
        self.assertIn('if (removeFunctionality) return;', P)
        self.assertIn('if (RetainWeldConfigModule(source, module))', P)
        self.assertIn('IsWeldAnimationModule(module) || IsWeldCargoBay(module) || IsWeldAnimationGroup(module)', S)
        self.assertIn('source.MergedDefinitions.Add(module, definition);', P)
        self.assertIn('source.OwnedAnimationGroups.Add(group);', P)
        self.assertIn('if (modules.Any(IsWeldAnimationController) || modules.Any(IsWeldNonTrackingSolar) || modules.Any(IsWeldAnimationGroup))', S)
    def test_invalid_bindings_rejected_and_native_names_checked(self):
        self.assertIn('if (bindings.Count == 0 || !resolvedNames.Add(actualName))', P)
        self.assertIn('modules.SelectMany(WeldConfiguredAnimationNames)', S)
        self.assertIn('animationGroups.Length != expectedGroups.Length', S)
        self.assertIn('m.GetValue(field) ?? "") != (expectedGroups[i].GetValue(field) ?? "")', S)
        self.assertIn('SelectMany(WeldedPartExporter.WeldConfiguredAnimationNames)', L)
        self.assertIn('names.AddRange(WeldedPartExporter.WeldConfiguredAnimationNames(group))', M)
if __name__ == '__main__': unittest.main()
