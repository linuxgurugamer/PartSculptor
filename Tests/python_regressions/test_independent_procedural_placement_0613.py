"""Source contracts for independent editor placement; not a KSP runtime test."""
import unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
GEN=(ROOT/'PartSculptor/ProceduralPartGenerator.cs').read_text()
from weld_sources import EXPORT_PATHS, EXPORT_SOURCE
EXP=EXPORT_SOURCE + '\n' + EXPORT_PATHS
class IndependentPlacement0613(unittest.TestCase):
    def test_thumbnail_matches_shape_rows(self):
        for token in ['int shapeRows=(Shapes.Length+1)/2','float shapeHeight=shapeRows*rowHeight','GUI.skin.button.margin','Shapes,2,GUILayout.Height(shapeHeight)','GetRect(shapeHeight,shapeHeight,GUILayout.Width(shapeHeight),GUILayout.Height(shapeHeight))']:
            self.assertIn(token,GEN)
    def test_generator_footer_has_only_preview_instantiate_and_close(self):
        draw=GEN.split('void Draw(int id)',1)[1].split('void DrawShapeThumbnail',1)[0]
        self.assertNotIn('"Export part"',draw)
        self.assertNotIn('MorphedPartExporter.ExportGenerated',draw)
        self.assertIn('"Preview / edit config"',draw)
        self.assertIn('(window.width-40)/3',draw)
        instantiate=draw.split('"Instantiate in editor"',1)[1]
        self.assertIn('pendingPrimitive=preview',instantiate)
        self.assertNotIn('ExportGenerated',instantiate)
        self.assertIn('savedGeometryKey!=geometryKey',instantiate)
        self.assertIn('"Close"',instantiate)
        self.assertNotIn('instantiateInEditor',GEN)
    def test_backing_assets_separate_from_exports(self):
        body=EXP.split('internal static string SaveGeneratedEditorPart(',1)[1].split('static string SaveGeneratedAssets',1)[0]
        self.assertIn('GeneratedPartValidator.Validate(cfg,name)',body)
        self.assertIn('ParentFor(PartExportKind.Generated, editorPlacement: true)',body)
        self.assertIn('part.GetNode("MODEL").SetValue("model",GeneratedPartsDirectory+"/"+name+"/model",true)',body)
        self.assertIn('SaveGeneratedAssets(primitive,name,text.ToString(),parent,',body)
        self.assertIn('GeneratedPartsDirectory = "PartSculptor/GeneratedParts"',EXP)
        self.assertIn('PartExportPaths.GeneratedPartsDirectory + "/" + name',GEN)
    def test_name_namespace_covers_both_directories(self):
        body=EXP.split('static bool NameInUse(',1)[1].split('internal static string SuggestName',1)[0]
        for token in ['PartLoader.LoadedPartsList','parent, ExportParent(), GeneratedPartsParent()','NormalizePartName(Path.GetFileName(existing))','StringComparison.OrdinalIgnoreCase']:
            self.assertIn(token,body)
    def test_placement_does_not_call_export_action(self):
        body=GEN.split('IEnumerator InstantiateGenerated(',1)[1].split('void OnGUI()',1)[0]
        self.assertNotIn('ExportGenerated(',body)
        self.assertLess(body.index('SaveGeneratedEditorPart('),body.index('GeneratedEditorPart.Register('))
        self.assertIn('SpawnPart(info)',body)
        self.assertIn('OnPodSpawn(info)',body)
if __name__=='__main__':unittest.main()
