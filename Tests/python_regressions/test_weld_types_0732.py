"""Shared welding data should be usable without a nested exporter or writer type."""
import re
import unittest
import xml.etree.ElementTree as ET
from weld_sources import ROOT

TYPES = """WeldSource WeldSelection WeldInstanceIgnores WeldAnimationGroup
WeldAnimationBinding WeldSampleNode WeldSampleChannel WeldSampleCurve WeldFeatures
WeldModuleAudit WeldModuleAuditRow WeldModulePartAudit WeldModuleInstanceRow
WeldEngineModuleGroup WeldLegacyTransform WeldedResource""".split()


class WeldTypes(unittest.TestCase):
    def test_compiled_namespace_types(self):
        project = ET.parse(ROOT / 'PartSculptor.csproj')
        includes = [item.get('Include') for item in project.iter() if item.tag.endswith('Compile')]
        for name in TYPES:
            with self.subTest(name=name):
                self.assertEqual(includes.count('Welding\\' + name + '.cs'), 1)
                body = (ROOT / 'Welding' / (name + '.cs')).read_text()
                self.assertIn('namespace PartSculptor', body)
                self.assertRegex(body, r'(?m)^    internal (?:sealed class|enum) ' + name + r'\b')
                self.assertNotIn('MorphedPartExporter', body)
                self.assertNotIn('StaticMuWriter', body)

    def test_no_nested_references_or_duplicate_declarations(self):
        source = '\n'.join(p.read_text(encoding='utf-8-sig') for p in ROOT.rglob('*.cs'))
        self.assertNotIn('WeldPlanBuilder.Selection', source)
        self.assertNotRegex(source, r'\b(?:MorphedPartExporter|WeldedPartExporter|Exporter|StaticMuWriter)\.(?:' +
                            '|'.join(TYPES) + r')\b')
        declarations = re.findall(r'\b(?:class|enum) (\w+)', source)
        for name in TYPES:
            self.assertEqual(declarations.count(name), 1, name)

    def test_exclusion_view_and_aliases(self):
        ignores = (ROOT / 'Welding/WeldInstanceIgnores.cs').read_text()
        self.assertIn('IsTypeIgnored(Name(key), Types) || ForPart(part).Contains(key)', ignores)
        self.assertIn('WeldRules.IsControlSurfaceGroup(type)', ignores)
        self.assertIn('ignoredModules.Any(WeldRules.IsControlSurfaceGroup)', ignores)
        self.assertIn('type == "Welded") return false', ignores)
