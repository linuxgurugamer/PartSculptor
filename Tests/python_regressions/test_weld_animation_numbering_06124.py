"""Source regression contracts for independent, numbered welded animations."""
from pathlib import Path
import unittest
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
PLAN = S.split('static void PlanWeldAnimations(', 1)[1].split('static void PlanWeldCargoBays(', 1)[0]
BAY = S.split('static void PlanWeldCargoBays(', 1)[1].split('static void ValidateWeldAnimationConfig(', 1)[0]
class WeldAnimationNumbering(unittest.TestCase):
    def test_no_cross_part_coalescing(self):
        self.assertNotIn('keys.TryGetValue', PLAN)
        self.assertNotIn('WeldSignature(definition)', PLAN)
        self.assertNotIn('source.MergedModules.Add(module)', PLAN)
        self.assertIn('var group = new WeldAnimationGroup', PLAN)
        self.assertIn('source.AnimationProviders.Add(module, group)', PLAN)
        self.assertIn('group.Bindings.AddRange(bindings)', PLAN)
    def test_duplicate_first_occurrence_also_numbered(self):
        self.assertIn('groups.GroupBy(g => g.Name, StringComparer.Ordinal)', PLAN)
        self.assertIn('if (safe && nameCounts[name] == 1)', PLAN)
        self.assertIn('name = stem + "_" + (++suffix).ToString(CultureInfo.InvariantCulture)', PLAN)
        self.assertIn('nextSuffix.TryGetValue(stem, out suffix)', PLAN)
        self.assertIn('nextSuffix[stem] = suffix;', PLAN)
    def test_preserve_existing_suffixes(self):
        self.assertIn('new HashSet<string>(nameCounts.Keys, StringComparer.Ordinal)', PLAN)
        self.assertIn('while (reservedNames.Contains(name) || !usedNames.Add(name));', PLAN)
        self.assertIn('string stem = safe ? name : WeldAnimationToken(name);', PLAN)
    def test_each_clip_and_config_share_final_name(self):
        self.assertIn('group.Name = name;', PLAN)
        self.assertIn('definition.AddValue("animationName", group.Name)', PLAN)
        self.assertIn('copy.AddValue("animationName", animationGroup.Name)', S)
        self.assertIn('w.Write(group.Name);', S)
    def test_cargo_references_own_source(self):
        self.assertIn('finalIndices.Add(group, index)', BAY)
        self.assertIn('source.AnimationProviders.TryGetValue(modules[localIndex], out group)', BAY)
        self.assertIn('definition.SetValue("DeployModuleIndex", finalIndex.ToString', BAY)
        self.assertIn('modules[provider].GetValue("animationName") != providers[i]', S)
if __name__ == '__main__': unittest.main()
