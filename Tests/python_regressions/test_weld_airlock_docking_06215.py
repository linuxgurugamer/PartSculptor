"""Source integration checks; KSP deployment and native clip loading need live tests."""
from pathlib import Path
import unittest
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
PLAN = S.split('static void PlanWeldDockingAnimations(', 1)[1].split('static void ResolveWeldDockingIndices(', 1)[0]
FINAL = S.split('static void ResolveWeldDockingIndices(', 1)[1].split('static void ValidateWeldAnimationConfig(', 1)[0]
ANIM = S.split('static void PlanWeldAnimations(', 1)[1].split('static void NumberWeldAnimationActions(', 1)[0]
class AirlockDocking(unittest.TestCase):
    def test_only_dynamic_airlock_with_other_crew_capacity(self):
        for token in ['IsWeldAnimationModule(module) && ConfigNumber(module, "CrewCapacity", 0) > 0',
                      'other != source && !HasWeldSeparator(other.Part) && other.Part.CrewCapacity > 0',
                      'definition.AddValue("CrewCapacity", "0")', 'source.FixedAirlockCrewModules.Add(module)']:
            self.assertIn(token, ANIM)
        self.assertIn('crewCapacity += p.CrewCapacity;', S)
        self.assertIn('cfg.AddValue("CrewCapacity", crewCapacity.ToString', S)
    def test_capture_before_filtering_and_remap_by_source_ordinal(self):
        self.assertLess(S.index('source.OriginalModuleSlots ='), S.index('RemoveIgnoredWeldModules(source.Config);'))
        for token in ['originalDocks[i].GetValue("deployAnimationController")', 'IsWeldAnimationModule(original[local])',
                      'original.Take(local).Count(IsWeldAnimationModule)', 'source.AnimationProviders.TryGetValue(animations[ordinal], out group)',
                      'source.DockingAnimationProviders.Add(dock, group.Name)', 'if (local == -1) continue;']:
            self.assertIn(token, PLAN)
    def test_remap_after_fuel_and_final_module_order(self):
        self.assertIn('if (IsWeldDockingNode(module)) continue;', S)
        self.assertIn('Enumerable.Range(0, modules.Length)', FINAL)
        self.assertIn('modules[j].GetValue("animationName") == clip', FINAL)
        self.assertIn('docks[i].AddValue("deployAnimationController", index)', FINAL)
        self.assertLess(S.index('tanks = ApplyWeldFuelBlocks(cfg'), S.index('ResolveWeldDockingIndices(cfg, sources, false)'))
        self.assertLess(S.index('PlanWeldB9Modules(result'), S.index('PlanWeldDockingAnimations(result'))
    def test_validate_final_binding_and_unique_clips(self):
        self.assertIn('if (!removeFunctionality) ResolveWeldDockingIndices(cfg, sources, true);', S)
        self.assertIn('matches[0].GetValue("CrewCapacity") != "0"', S)
        self.assertIn('if (removeFunctionality) return;', PLAN)
        self.assertIn('while (reservedNames.Contains(name) || !usedNames.Add(name))', ANIM)
        self.assertIn('definition.AddValue("animationName", group.Name)', ANIM)
        self.assertIn('w.Write(group.Name);', S)
if __name__ == '__main__': unittest.main()
