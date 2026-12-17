"""Source contracts for filtered planning and duplicate sibling paths."""
from pathlib import Path
import unittest
S = (Path(__file__).resolve().parents[2]/'PartSculptor/MorphedPartExporter.cs').read_text()
class ExclusionPlanning(unittest.TestCase):
    def test_grouped_and_instance_selection(self):
        self.assertEqual(S.count('ignoredInstances = WeldInstanceIgnores.Combine(ignoredInstances, ignoredModules);'), 2)
        self.assertIn('IsUserIgnoredWeldModule(Name(key), Types) || ForPart(part).Contains(key)', S)
        self.assertIn('IsUserIgnoredWeldModule(pair.Value.GetValue("name"), source.InstanceIgnores.Types)', S)
        self.assertIn('nextWeldDirtyRefresh = 0f;', S)
        self.assertIn('if (ignored || ignoredType) hasError = false;', S)
    def test_before_checks_and_sampling(self):
        prep = S.split('static List<WeldSource> PrepareWeld(',1)[1]
        for marker in ('HasWeldWheel(source.Part', 'HasWeldParachute(source.Part', 'HasWeldDeployable(source.Part', 'ValidateWeldEngineConfigs(result)', 'PlanWeldAnimations(result'):
            self.assertLess(prep.index('ApplySourceInstanceIgnores(source, removeFunctionality)'),prep.index(marker))
        self.assertIn('Restore the provider or ignore its dependent module.', S)
    def test_matching_wrapper_and_curve_path(self):
        path = S.split('static string WeldAnimationPath(',1)[1].split('static void BuildWeldSampleHierarchy(',1)[0]
        self.assertIn('if (matches > 1)',path)
        self.assertIn('source.AnimationParents.TryGetValue(t, out wrapper)',path)
        self.assertLess(path.index('segments.Add(name)'),path.index('segments.Add(wrapper)'))
        self.assertLess(path.index('segments.Add(wrapper)'),path.index('segments.Reverse()'))
        writer=S.split('currentWeldSource.AnimationParents.TryGetValue(child, out wrapper)',1)[1]
        self.assertLess(writer.index('TransformRecord(w, wrapper, Vector3.zero, Quaternion.identity, Vector3.one'),writer.index('WriteObject(w, child)'))
        self.assertNotIn('Ambiguous welded animation path:', S)
