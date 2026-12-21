"""Source contracts for welding configuration aggregation; actual KSP loading is manual."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
from weld_sources import method, EXPORT_SOURCE, EXPORT_PATHS
SRC = EXPORT_SOURCE + '\n' + EXPORT_PATHS
VALUES = SRC.split('static void CopyWeldValues(',1)[1].split('static void WeldDefault(',1)[0]
CFG = method(SRC, 'internal static void ResolveWeldCrew(') + method(SRC, 'static ConfigNode BuildWeldedConfig(') + method(SRC, 'static void CollectWeldResources(') + method(SRC, 'static void WriteWeldResources(')
class WeldConfig0610(unittest.TestCase):
    def test_feature_renamed(self):
        for token in ('guiName = "Weld parts..."', '"Export welded part"', '"_Welded" : "_Welded_"', '"I understand the weld warning"'):
            self.assertIn(token, SRC)
        self.assertNotIn('Merge parts', SRC)
        self.assertNotIn('GUILayout.Button("Weld parts..."', (ROOT/'PartSculptor/PartSculptorControlsWindow.cs').read_text())
        self.assertIn('guiName = "Weld parts..."', SRC)
    def test_reference_metadata(self):
        self.assertIn('ConfigNode first = sources[0].Config;', CFG)
        self.assertIn('cfg.AddValue("title", WeldTitleConfigValue(title, name, out encodedTitle))', CFG)
        self.assertIn('cfg.AddValue("description", WeldDescription(ResolveDisplayText(first.GetValue("description")))', CFG)
    def test_minimum_across_all_configs(self):
        for token in ('foreach (WeldSource source in sources)', 'foreach (WeldSource candidate in sources)', 'if (values.Length == 0) continue;', 'double.TryParse(values[0]', 'minimum = Math.Min(minimum, value)', 'if (numeric) cfg.AddValue(key, Number(minimum));', 'else foreach (string value in first) cfg.AddValue(key, IsWeldNodeReference(key) ? RemapWeldNodeName(value, source.AttachmentNodeNames) : value);'):
            self.assertIn(token, VALUES)
        self.assertIn('CopyWeldValues(cfg, sources, removeFunctionality)', CFG)
        self.assertIn('entryCost = Math.Min(entryCost, ConfigNumber(original, "entryCost", double.PositiveInfinity))', CFG)
    def test_geometry_and_additive_fields_excluded_from_scalar_copy(self):
        skip = SRC.split('static bool SkipWeldValue(',1)[1].split('static void CopyWeldValues',1)[0]
        self.assertIn('SkipValue(key)', skip)
        self.assertIn('key.StartsWith("node_", StringComparison.Ordinal)', skip)
        self.assertIn('key == "attachRules"', skip)
        for token in ('mass = plan.DryMass, cost = plan.DryCost + plan.SourceResourceCost;', 'crewCapacity += p.CrewCapacity;', 'cfg.AddValue("scale", "1")', 'cfg.AddValue("rescaleFactor", "1")'):
            self.assertIn(token, CFG)
    def test_tank_capacities_and_amounts_combined_by_name(self):
        for token in ('SortedDictionary<string, WeldedResource>', 'resources.TryGetValue(r.resourceName, out welded)', 'welded.Amount += r.amount; welded.Capacity += r.maxAmount;', 'resource.SetValue("maxAmount", Number(r.Capacity), true)', 'resource.SetValue("amount", Number(r.Amount), true)', 'welded.Template = Copy(resourceConfig)', 'cfg.AddNode(resource)'):
            self.assertIn(token, CFG)
        self.assertEqual(CFG.count('foreach (var item in resources)'), 1)
