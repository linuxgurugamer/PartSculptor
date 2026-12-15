"""Source-level checks for external seat isolation; KSP boarding needs runtime tests."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
PLAN = S.split('static void PlanWeldKerbalSeats(', 1)[1].split('static void PlanWeldControlSurfaces(', 1)[0]
COPY = S.split('static ConfigNode CopyWeldEngineModule(', 1)[1].split('static List<WeldSource> PrepareWeld(', 1)[0]
VALIDATE = S.split('static void ValidateWeldAnimationConfig(', 1)[1].split('var bays = modules.Where', 1)[0]
class WeldKerbalSeats(unittest.TestCase):
    def test_seat_binding_is_source_local(self):
        for token in ('if (removeFunctionality) return;', 'IgnoreModule("KerbalSeat")', 'modules.Length != live.Length',
                      'ExponentBinding.FindMember(live[i].GetType(), "seatPivotName")',
                      't.GetComponentInParent<Part>() == source.Part', 't.gameObject.activeInHierarchy',
                      'matches.Length != 1 || !bound.Add(target)', 'other.TransformNames.Values.Contains(renamed)'):
            self.assertIn(token, PLAN)
    def test_unique_names_and_model_output(self):
        for token in ('s.TransformNames.Values', 's.LegacyTransforms.Select(t => t.Name)',
                      '"weld_seat_" + index.ToString', 'i.ToString(CultureInfo.InvariantCulture)',
                      'while (!used.Add(renamed))', 'source.TransformNames.Add(target, renamed)',
                      'definition.SetValue("seatPivotName", target, true)', 'source.MergedDefinitions.Add(modules[i], definition)'):
            self.assertIn(token, PLAN)
        self.assertIn('value.name.Equals("seatPivotName", StringComparison.OrdinalIgnoreCase)', S)
        self.assertIn('RemapWeldTransformReferences(copy, source.TransformNames);', COPY)
        self.assertIn('weldTransformNames = source.TransformNames;', S)
        self.assertIn('weldTransformNames.TryGetValue(t.name, out exportName)', S)
        self.assertIn('TransformRecord(w, exportName, t.localPosition, t.localRotation, t.localScale', S)
    def test_independent_modules_and_validation(self):
        self.assertIn('if (IsWeldKerbalSeat(module)) continue;', S)
        self.assertLess(S.index('PlanWeldKerbalSeats(result'), S.index('PlanWeldAnimations(result'))
        self.assertLess(S.index('PlanWeldKerbalSeats(result'), S.index('PlanDuplicateEngineModules(result'))
        self.assertIn('seatNames.Count != seats.Length', VALIDATE)
        self.assertIn('!seatNames.SetEquals(expectedSeats)', VALIDATE)
        self.assertIn('m.GetValues("seatPivotName").Length != 1', VALIDATE)
        self.assertIn('ValidateWeldAnimationConfig(configText, sources, removeFunctionality);', S)
if __name__ == '__main__': unittest.main()
