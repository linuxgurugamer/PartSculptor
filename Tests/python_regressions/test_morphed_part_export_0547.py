"""Source contracts for the new exporter. Actual MU loading requires KSP."""
import re
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
from weld_sources import FILES, EXPORT_PATHS, EXPORT_SOURCE, PART_EXPORT_POLICY
SRC = EXPORT_SOURCE + '\n' + EXPORT_PATHS
MAIN = (ROOT/'PartSculptor/PartSculptor.cs').read_text()
class MorphedPartExport0547(unittest.TestCase):
    def test_name_policy(self):
        pattern = re.search(r'ValidName = new Regex\(@"([^"]+)"', SRC)[1].replace(r'\z',r'\Z')
        for name in ('Tank-2','my_part','A1','_','9'):
            self.assertIsNotNone(re.fullmatch(pattern,name))
        for name in ('','my part','../tank','a.b','a/b','a\\b','a\n','é','a:1','a\t'):
            self.assertIsNone(re.fullmatch(pattern,name))
        self.assertIn('DeviceName.IsMatch(name)', SRC)
        self.assertIn('name.Length > 80', SRC)
    def test_editor_action_and_lifetime(self):
        self.assertIn('public void ExportMorphedPart()', SRC)
        self.assertIn('guiActiveEditor = true', SRC)
        self.assertIn('MorphedPartExportWindow.DrawFor(this)', MAIN)
        self.assertIn('MorphedPartExportWindow.CloseFor(this)', MAIN)
        self.assertIn('Compile Include="Export\\Morphed\\MorphedPartExporter.cs"', (ROOT/'PartSculptor/PartSculptor.csproj').read_text())
    def test_native_mu_records(self):
        for code in ('w.Write(76543); w.Write(5); w.Write(name);','w.Write(Child); WriteObject(w, model); w.Write(EndChild);','w.Write(Materials);','w.Write(Textures);','w.Write(MeshStart);','w.Write(MeshEnd);','m.GetTriangles(i)','filter.sharedMesh','mc.sharedMesh'):
            self.assertIn(code,SRC)
        self.assertIn('child.GetComponentInParent<Part>() == part',SRC)
        self.assertIn('child.gameObject.activeSelf',SRC)
    def test_config_bakes_geometry_and_resources(self):
        for code in ('cfg.AddValue("scale", "1")','cfg.AddValue("rescaleFactor", "1")','cfg.AddValue("mass", Number(mass))','Vector(node.position)','Vector(node.orientation)','node.size.ToString','Number(r.amount)','Number(r.maxAmount)','r.amount * r.info.unitCost','ExportDirectory + "/" + name + "/model"'):
            self.assertIn(code,SRC)
        self.assertIn('key == "PartSculptorBakedExport"', FILES['PartExportUtilities'])
        self.assertIn('~PartSculptorBakedExport[true]',(ROOT/'GameData/PartSculptor/Patches/PartSculptor.cfg').read_text())
        self.assertIn('"ModulePartSculptor", "TweakScale", "ModulePartVariants"',PART_EXPORT_POLICY)
    def test_atomic_output_and_no_overwrite(self):
        self.assertIn('PartLoader.LoadedPartsList',SRC)
        self.assertIn('Directory.GetFileSystemEntries(folder)',SRC)
        self.assertLess(SRC.index('writer.Save(model'), SRC.index('WriteLocalizedPartConfig(temporary, name, configText'))
        self.assertLess(SRC.index('WriteLocalizedPartConfig(temporary, name, configText'),SRC.index('Directory.Move(temporary, destination)'))
        self.assertIn('finally { if (Directory.Exists(temporary)) Directory.Delete(temporary, true); }',SRC)
    def test_static_snapshot_and_texture_validation(self):
        self.assertIn('Export modified snapshot',SRC)
        self.assertIn('Unsupported functional module:',SRC)
        self.assertIn('Skinned meshes are not supported:',SRC)
        self.assertIn('File.Copy(source, Path.Combine(folder, file))',SRC)
        self.assertIn('GameDatabase.Instance.GetTexture(url, normal) == tex',SRC)
        self.assertIn('Texture has no identifiable source asset:',SRC)
    def test_collider_snapshot(self):
        self.assertIn('faceMorph.SyncRingColliderStates()',SRC)
        self.assertIn('morph.IsExportBodyCollider(mc)',SRC)
        self.assertIn('if (!c.enabled',SRC)
        self.assertIn('ValidateGeometry(0, 0)',SRC)
        self.assertIn('if (colliderIndex++ == 0) WriteCollider',SRC)
