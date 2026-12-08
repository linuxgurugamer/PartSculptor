"""Offline source contracts. B9/Unity runtime verification is in the companion test plan."""
from pathlib import Path
import unittest
ROOT = Path(__file__).resolve().parents[2]
SRC = (ROOT / 'PartSculptor/MorphedPartExporter.cs').read_text()
B9 = SRC.split('static bool IsWeldB9(', 1)[1].split('static bool IsWeldVisualSwitcher(', 1)[0]
PREP = SRC.split('static List<WeldSource> PrepareWeld(', 1)[1].split('static Vector3 WeldPoint(', 1)[0]
DUP = SRC.split('static void PlanDuplicateEngineModules(', 1)[1].split('static void PlanWeldThrustProviderIndices(', 1)[0]
class WeldB9Merge0691(unittest.TestCase):
    def test_additive_volume_and_subtype_fields(self):
        for token in ('"baseVolume", Number(WeldB9Sum(group.Select(WeldB9Volume)))',
                      '{ "volumeAdded", "addedMass", "addedCost" }',
                      'WeldB9Sum(originals.Select(s => WeldB9Number(s[i], field)))',
                      'WeldB9Member(live, "baseVolume")', 'WeldB9Number(item.Module, "baseVolume")'):
            self.assertIn(token, B9)
        self.assertIn('ConfigNode result = Copy(group[0].Module)', B9)
        self.assertIn('Math.Abs(total) > float.MaxValue', B9)
    def test_signature_preserves_conditions_and_nonadditive_settings(self):
        for token in ('new ConfigNode(module.name)', 'shape.AddNode(node.name)',
                      'v.name != "baseVolume" && v.name != "moduleID"',
                      '!WeldB9AdditiveFields.Contains(v.name)', 'subtype.AddNode(Copy(child))',
                      'WeldSignature(shape)', 'n.name.StartsWith("SUBTYPE:", StringComparison.Ordinal)'):
            self.assertIn(token, B9)
    def test_default_subtype_and_mixed_selections(self):
        for token in ('WeldB9Member(live, "CurrentSubtype")', 'current.Length > 1',
                      'Select the same subtype before welding', 'selected.Length != 1',
                      'selected[0].SetValue("defaultSubtypePriority"'):
            self.assertIn(token, B9)
    def test_conflicts_and_unique_ids(self):
        for token in ('GetConfigNodes("B9_TANK_TYPE")', 'WeldB9Resources(definition, tankTypes)',
                      '!managed.Add(resource)', 'WeldB9Linked(source, module)',
                      'parents.Contains(id)', 'definition.SetValue("moduleID", unique, true)',
                      '!reserved.Add(unique)', 'missing or ambiguous retained parent'):
            self.assertIn(token, B9)
    def test_merged_switcher_not_baked_twice(self):
        self.assertIn('duplicate.Source.MergedModules.Add(duplicate.Module)', B9)
        self.assertIn('duplicate.Source.MergedB9Modules.Add(duplicate.Module)', B9)
        self.assertIn('omitted.ExceptWith(source.MergedB9Modules)', PREP)
        self.assertIn('first.Source.MergedDefinitions.Add(first.Module, definition)', B9)
        self.assertIn('if (IsWeldB9(module)) continue;', DUP)
        self.assertIn('FindWeldB9Live(p, config)', SRC)
    def test_shared_plan_static_and_active_visual_filters(self):
        self.assertIn('if (removeFunctionality) return;', B9.split('static void PlanWeldB9Modules(', 1)[1])
        self.assertIn('if (!RetainWeldConfigModule(source, module)) continue;', B9)
        self.assertIn('return WeldB9Subtypes(module).Any(subtype =>', SRC)
        self.assertLess(PREP.index('PlanWeldB9Modules(result, removeFunctionality);'), PREP.rindex('PlanWeldThrustProviderIndices(result, removeFunctionality);'))
        self.assertLess(PREP.index('PlanWeldB9Modules(result'), PREP.index('RetainedWeldModules(p'))
        self.assertIn('PrepareWeld(anchor, parts, false, removeFunctionality, useOriginalConfig)', SRC)
        self.assertIn('PrepareWeld(anchor, parts, true, removeFunctionality, useOriginalConfig)', SRC)
if __name__ == '__main__': unittest.main()
