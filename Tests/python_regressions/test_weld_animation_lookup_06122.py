"""Source integration checks for the live animation resolver (Unity runtime required)."""
from pathlib import Path
import unittest
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
LOOKUP = S.split('static ModuleAnimateGeneric FindWeldLiveAnimationModule(', 1)[1].split('static void PlanWeldAnimations(', 1)[0]
PLAN = S.split('static void PlanWeldAnimations(',1)[1].split('static void PlanWeldCargoBays(',1)[0]
class WeldAnimationLookup(unittest.TestCase):
    def test_unique_controller_matching(self):
        for token in ['m.animationName == name && m.moduleID == id', 'exact.Length > 1', 'byId.Length == 1 && configs.Count', 'live.Length == 1 && configs.Length == 1']:
            self.assertIn(token, LOOKUP)
    def test_live_controller_and_stock_lookup(self):
        for token in ['live.GetAnimation()', 'live.GetState()', 'controllerClip = state.clip', 'actualName = live.animationName', 'source.Part.FindModelAnimators(actualName)']:
            self.assertIn(token, LOOKUP)
    def test_clip_alias_and_valid_duration(self):
        for token in ['animation.GetClip(name)', 'state.name == name || state.clip.name == name', 'aliases.Count == 1', 'clip.length > 0', '!float.IsNaN(clip.length)', '!float.IsInfinity(clip.length)']:
            self.assertIn(token, LOOKUP)
        self.assertNotIn('!b.Clip.legacy', PLAN)
    def test_model_ownership_and_root(self):
        for token in ['source.Part.GetComponentsInChildren<Animation>(true)', 'owner != source.Part.transform', 'animation.gameObject.activeInHierarchy', 'source.Model.IsChildOf(root)']:
            self.assertIn(token, LOOKUP)
        self.assertIn('throw new InvalidOperationException("Animation target is outside the welded model:', S)
    def test_resolved_name_and_diagnostics(self):
        for token in ['configured=', 'resolved=', 'states=', 'resolved clip=']:
            self.assertIn(token, LOOKUP)
        for token in ['ResolveWeldAnimationBindings(source, module, out actualName)', 'resolvedNames.Add(actualName)', 'definition.AddValue("animationName", actualName)', 'WeldAnimationToken(name)', 'definition.AddValue("animationName", group.Name)']:
            self.assertIn(token, PLAN)
        self.assertLess(PLAN.index('definition.AddValue("animationName", actualName)'), PLAN.index('source.MergedDefinitions.Add(module, definition)'))
if __name__ == '__main__': unittest.main()
