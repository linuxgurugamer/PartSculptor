"""Verify extraction of the original single-part module policy."""
import re
from weld_sources import ROOT as validation_root
import unittest
from weld_sources import ROOT, PART_EXPORT_POLICY, FILES

class PartExportPolicy0725(unittest.TestCase):
    def test_original_lists_and_matching_preserved(self):
        expected = {
            'Passive': {'ModuleTestSubject', 'ModulePartInfo', 'ModuleCommand',
                        'ModuleReactionWheel', 'ModuleSAS', 'ModuleScienceContainer',
                        'ModuleDataTransmitter'},
            'AlwaysOmit': {'ModuleCargoPart', 'ModuleInventoryPart'},
            'Baked': {'ModulePartSculptor', 'TweakScale', 'ModulePartVariants',
                      'ExcludePartSculptor'},
        }
        for name, members in expected.items():
            definition = PART_EXPORT_POLICY.split('HashSet<string> ' + name + ' =', 1)[1].split(';', 1)[0]
            self.assertEqual(set(re.findall(r'"(\w+)"', definition)), members)
            self.assertIn('StringComparer.Ordinal', definition)
        self.assertIn('.Concat(AlwaysOmit)', PART_EXPORT_POLICY)
        for method, collection in [('IsPassive', 'Passive'), ('IsBaked', 'Baked'), ('ShouldOmit', 'AlwaysOmit')]:
            self.assertIn('internal static bool ' + method + '(string moduleName) => ' + collection + '.Contains(moduleName);', PART_EXPORT_POLICY)

    def test_policy_is_independent_and_compiled(self):
        self.assertIn('internal static class PartExportPolicy', PART_EXPORT_POLICY)
        self.assertNotIn('WeldRules.', PART_EXPORT_POLICY)
        self.assertNotIn('UnityEngine', PART_EXPORT_POLICY)
        self.assertIn('Compile Include="Export\\Morphed\\PartExportPolicy.cs"', (ROOT/'PartSculptor.csproj').read_text())
        runner = ROOT.parent/'Tests/RegressionRunner'
        self.assertIn('Export/Morphed/PartExportPolicy.cs', (runner/'RegressionRunner.csproj').read_text())
        self.assertIn('IndividualPartExportPolicy();', (runner/'Program.cs').read_text())

    def test_existing_callers_use_the_policy(self):
        for file in ('MorphedPartExporter',):
            source = FILES[file]
            self.assertNotRegex(source, r'\b(?:Passive|AlwaysOmit|Baked)\.Contains\b')
            self.assertNotRegex(source, r'HashSet<string> (?:Passive|AlwaysOmit|Baked)\b')
            self.assertIn('PartExportPolicy.IsPassive(', source)
            self.assertIn('PartExportPolicy.IsBaked(', source)
        source = FILES['MorphedPartExporter']
        self.assertIn('Any(PartExportPolicy.ShouldOmit)', source)
        self.assertIn('PartExportPolicy.IsBaked(type) && !PartExportPolicy.ShouldOmit(type)', (validation_root / 'Export/Morphed/MorphedPartValidator.cs').read_text())
