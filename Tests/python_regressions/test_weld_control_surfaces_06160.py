"""Source integration checks; flight behavior requires KSP."""
import unittest
from pathlib import Path
SRC = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
PLAN = SRC.split('static void PlanWeldControlSurfaces(',1)[1].split('static void PlanWeldAnimationPathNames(',1)[0]
class WeldControlSurfaceTests(unittest.TestCase):
    def test_independent_source_binding(self):
        for token in ['live[i].transformName', '"obj_ctrlSrf"', 't.GetComponentInParent<Part>() == source.Part', 'matches.Length != 1', '"weld_ctrlsurface_" + index', 'while (!used.Add(renamed))', 'source.TransformNames[target] = renamed', 'definition.SetValue("transformName", target, true)', 'source.MergedDefinitions[modules[i]] = definition']:
            self.assertIn(token, PLAN)
    def test_pipeline_and_no_dedup(self):
        self.assertLess(SRC.index('PlanWeldControlSurfaces(result'), SRC.index('PlanWeldAnimations(result'))
        self.assertIn('IsWeldNonTrackingSolar(module) || IsWeldControlSurface(module)) continue;', SRC)
        self.assertIn('RemapWeldTransformReferences(copy, source.TransformNames);', SRC)
        self.assertIn('TransformRecord(w, exportName, t.localPosition', SRC)
        self.assertIn('if (removeFunctionality) return;', PLAN)
if __name__ == '__main__': unittest.main()
