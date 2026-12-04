"""Offline source contracts for real directory registration; run the manual KSP checklist too."""
from pathlib import Path
import unittest
ROOT=Path(__file__).resolve().parents[2]
REG=(ROOT/'PartSculptor/ProceduralPartGenerator.cs').read_text().split('internal static class GeneratedEditorPart',1)[1]
RES=REG.split('static UrlDir ResolveGeneratedDirectory(',1)[1].split('internal static IEnumerator Register(',1)[0]
class GeneratedDirectory0615(unittest.TestCase):
    def test_use_physical_constructor_not_relative_url_creation(self):
        self.assertIn('typeof(UrlDir),typeof(DirectoryInfo)',REG)
        self.assertIn('constructor.Invoke(new object[]{parent,new DirectoryInfo(path)})',REG)
        self.assertNotIn('.CreateDirectory(',REG)
        self.assertIn('Path.GetFullPath(Path.Combine(KSPUtil.ApplicationRootPath,"GameData"))',RES)
    def test_existing_children_and_new_registration(self):
        self.assertIn('child.url==expectedUrl||SameDirectory(child.path,expectedPath)',RES)
        self.assertIn('if(!current.children.Contains(next))current.children.Add(next)',RES)
        self.assertIn('if(created&&next!=null)current.children.Remove(next)',RES)
    def test_mismatch_diagnostics(self):
        for token in ('parentMatches=','urlMatches=','pathMatches=','DescribeDirectory(next)','DescribeDirectory(current)'):
            self.assertIn(token,RES)
    def test_scanned_file_reuse(self):
        self.assertIn('if(file!=null&&file.url==url)return file',REG)
        self.assertIn('if(addedConfigFile)dir.files.Add(configFile)',REG)
        self.assertIn('if(addedModelFile)dir.files.Add(modelFile)',REG)
        self.assertIn('if(addedConfigFile)dir.files.Remove(configFile)',REG)
        self.assertIn('if(addedModelFile)dir.files.Remove(modelFile)',REG)
    def test_no_duplicate_part_config(self):
        self.assertIn('if(configFile.configs.Count==0)configFile.AddConfig(config)',REG)
        self.assertIn('configFile.configs.Count!=1',REG)
        self.assertIn('configFile.configs[0].config.GetValue("name")!=name',REG)
        self.assertIn('var source=configFile.configs[0]',REG)
if __name__=='__main__':unittest.main()
