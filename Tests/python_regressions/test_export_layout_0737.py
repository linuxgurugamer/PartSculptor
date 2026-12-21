"""Check source and project paths on case-sensitive filesystems."""
import unittest
import xml.etree.ElementTree as ET
from weld_sources import ROOT, SOURCE_PATHS


def includes(project):
    return [node.get('Include').replace(chr(92), '/') for node in ET.parse(project).iter()
            if node.tag.split('}')[-1] == 'Compile']


class ExportLayout(unittest.TestCase):
    def test_project_has_exactly_one_entry_per_source(self):
        paths = includes(ROOT / 'PartSculptor.csproj')
        sources = [p.relative_to(ROOT).as_posix() for p in ROOT.rglob('*.cs')
                   if not {'obj', 'bin'}.intersection(p.relative_to(ROOT).parts)]
        self.assertCountEqual(paths, sources)
        self.assertEqual(len(paths), len({p.casefold() for p in paths}))

    def test_runner_links_exist(self):
        project = ROOT.parent / 'Tests/RegressionRunner/RegressionRunner.csproj'
        for path in includes(project):
            self.assertTrue((project.parent / path).is_file(), path)

    def test_export_paths(self):
        for relative in SOURCE_PATHS.values():
            self.assertTrue((ROOT / relative).is_file(), relative)
        for name in ('WeldPlan.cs', 'WeldSession.cs'):
            self.assertEqual(list(ROOT.rglob(name)), [ROOT / 'Welding' / name])
        self.assertIn('public class KBFilter', (ROOT / 'Welding/Runtime/KBFilter.cs').read_text())
