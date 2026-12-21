"""Source layout and entry points for the native model writer."""
import re
import unittest
from xml.etree import ElementTree
from weld_sources import FILES, MU_FILES, MU_SOURCE, ROOT, WELDED_EXPORT


class MuWriterLayout(unittest.TestCase):
    def test_project_includes_each_partial_once(self):
        project = ElementTree.parse(ROOT / 'PartSculptor.csproj')
        includes = [node.get('Include', '').replace(chr(92), '/') for node in project.iter()
                    if node.tag.split('}')[-1] == 'Compile']
        owners = {path.stem for path in ROOT.rglob('*.cs')
                  if 'class StaticMuWriter' in path.read_text(encoding='utf-8-sig')}
        self.assertEqual(owners, set(MU_FILES))
        for name in MU_FILES:
            self.assertEqual(includes.count('MuWriter/' + name + '.cs'), 1, name)
            self.assertIn('internal sealed partial class StaticMuWriter', FILES[name])

    def test_writer_responsibilities(self):
        for suffix, signature in [
            ('', 'internal StaticMuWriter('), ('.Single', 'internal void Save('),
            ('.Generated', 'internal static void SaveGenerated('), ('.Welded', 'internal void SaveWelded('),
            ('.Hierarchy', 'void WriteObject('), ('.Meshes', 'static void WriteMesh('),
            ('.Materials', 'void WriteMaterial('), ('.Textures', 'string ResolveTexture('),
            ('.Colliders', 'static void WriteCollider('), ('.WeldColliders', 'void PrepareStaticLandingLegs('),
            ('.WeldMaterials', 'Material SnapshotWeldMaterial('), ('.Animations', 'void WriteWeldAnimations(')]:
            self.assertIn(signature, FILES['StaticMuWriter' + suffix])
            self.assertEqual(MU_SOURCE.count(signature), 1)

    def test_same_writer_for_each_export_path(self):
        self.assertIn('writer.Save(model,', FILES['MorphedPartExporter'])
        self.assertIn('StaticMuWriter.SaveGenerated(', FILES['MorphedPartExporter'])
        self.assertIn('writer.SaveWelded(plan,', WELDED_EXPORT)
        self.assertNotIn('WeldPlanBuilder.', MU_SOURCE)
        # Existing editor reads supply diagnostic flags and the hatch label only.
        reads = re.findall(r'WeldedPartExportWindow\.session\.(\w+)', MU_SOURCE)
        self.assertEqual(set(reads), {'SourceId', 'LogDetails', 'LogRcs', 'LogColliders', 'LogAnimations'})
        self.assertEqual(len(reads), MU_SOURCE.count('WeldedPartExportWindow.'))
