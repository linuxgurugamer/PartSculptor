"""Check the standalone planning types alongside the legacy welding partials."""
import re
import unittest
import xml.etree.ElementTree as ET
from weld_sources import ROOT


class WeldingData(unittest.TestCase):
    def test_project_membership(self):
        project = ET.parse(ROOT / 'PartSculptor.csproj')
        paths = [e.get('Include').replace(chr(92), '/') for e in project.iter()
                 if e.tag.split('}')[-1] == 'Compile']
        for suffix in ('Session Plan PlanBuilder PartPlan ModulePlan ResourcePlan '
                       'TransformPlan AnimationPlan EffectPlan AttachmentPlan '
                       'Diagnostic PlanValidator PlanReport').split():
            name = 'Weld' + suffix
            path = 'Welding/' + name + '.cs'
            self.assertEqual(paths.count(path), 1)
            source = (ROOT / path).read_text()
            self.assertIn('namespace PartSculptor', source)
            self.assertIn('class ' + name, source)

    def test_enum_values_and_defaults(self):
        source = '\n'.join(p.read_text() for p in (ROOT / 'Welding').glob('*.cs'))
        for name, values in {
            'WeldPartAction': 'Undetermined Include VisualOnly Exclude Blocked PendingDecision',
            'WeldModuleAction': 'Undetermined Retain Merge Convert Bake Ignore Remove Blocked PendingDecision Exclude VisualOnly',
            'WeldSeverity': 'Information Advisory Warning Error',
            'WeldPlanState': 'Empty Building PendingDecision Invalid Ready Stale Failed',
        }.items():
            bodies = re.findall(r'internal enum ' + name + r'\s*\{([^}]+)\}', source)
            self.assertEqual(len(bodies), 1)
            self.assertEqual([v.strip() for v in bodies[0].split(',')], values.split())
