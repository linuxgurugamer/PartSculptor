"""Source contracts for runtime directory registration; no KSP runtime here."""
import unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
GEN=(ROOT/'PartSculptor/ProceduralPartGenerator.cs').read_text()
REG=GEN.split('internal static class GeneratedEditorPart',1)[1]
RES=REG.split('static UrlDir ResolveGeneratedDirectory(',1)[1].split('internal static IEnumerator Register(',1)[0]
class GeneratedDirectory0614(unittest.TestCase):
    def test_never_create_on_virtual_root(self):
        self.assertNotIn('db.root.CreateDirectory',REG)
        self.assertIn('root.AllDirectories',RES)
        self.assertIn('candidate.type==UrlDir.DirectoryType.GameData',RES)
        self.assertIn('candidate.url==""&&SameDirectory(candidate.path,gameData)',RES)
    def test_walk_real_directory_children(self):
        self.assertIn("url.Split('/')",RES)
        self.assertIn('foreach(UrlDir child in current.children)',RES)
        self.assertIn('bool created=next==null',RES)
        self.assertIn('next=CreatePhysicalChild(current,expectedPath)',RES)
        self.assertLess(RES.index('string.IsNullOrEmpty(current.path)'),RES.index('CreatePhysicalChild(current,expectedPath)'))
        self.assertIn('current=next',RES)
    def test_verify_physical_paths_and_urls(self):
        for token in ['Directory.Exists(expectedPath)','next.parent!=current','next.url!=expectedUrl','SameDirectory(next.path,expectedPath)','SameDirectory(current.path,destination)']:
            self.assertIn(token,RES)
    def test_resolve_before_registering_assets(self):
        self.assertLess(REG.index('UrlDir dir=ResolveGeneratedDirectory(db.root,url,destination)'),REG.index('var modelFile=FindOrCreateFile(dir'))
        self.assertLess(REG.index('UrlDir dir=ResolveGeneratedDirectory(db.root,url,destination)'),REG.index('db.databaseModel.Add(model)'))
        self.assertIn('modelFile.url!=url+"/model"',REG)
if __name__=='__main__':unittest.main()
