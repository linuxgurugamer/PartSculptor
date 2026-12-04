"""Offline source contracts, not execution of the Unity/KSP loader."""
import unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
GEN=(ROOT/'PartSculptor/ProceduralPartGenerator.cs').read_text()
EXPORT=(ROOT/'PartSculptor/MorphedPartExporter.cs').read_text()
class ProceduralEditorPlacement0612(unittest.TestCase):
    def test_shape_thumbnail_matches_grid_and_cached(self):
        for token in ['GetRect(shapeHeight,shapeHeight' ,'shapeImages[kind]==null','MakeShapeThumbnail(p.Kind)','const int size=128','texture.SetPixels32(pixels)','Destroy(image)']:
            self.assertIn(token,GEN)
    def test_wireframe_just_below_shape_buttons(self):
        draw=GEN.split('void Draw(int id)',1)[1].split('void DrawShapeThumbnail',1)[0]
        order=['GUILayout.SelectionGrid','DrawShapeThumbnail(thumbnail)','DrawWireframe(view)','p.Width=Float']
        self.assertEqual([draw.index(x) for x in order],sorted(draw.index(x) for x in order))
    def test_instantiate_saves_backing_before_registration(self):
        body=GEN.split('IEnumerator InstantiateGenerated(',1)[1].split('void OnGUI()',1)[0]
        self.assertLess(body.index('MorphedPartExporter.SaveGeneratedEditorPart'),body.index('GeneratedEditorPart.Register'))
        self.assertIn('pendingConfig=savedConfig??cfg',GEN)
        self.assertIn('"Instantiate in editor"',GEN)
        self.assertIn('Generated part saved to ',body)
    def test_native_part_placement_and_scene_guards(self):
        for token in ['EditorLogic.SelectedPart!=null','EditorLogic.RootPart==null','EditorLogic.fetch.OnPodSpawn(info)','EditorLogic.fetch.SpawnPart(info)','PartLoader.getPartInfoByName','ReleaseCompileLock()']:
            self.assertIn(token,GEN)
    def test_single_part_compiler_and_registered_model(self):
        reg=GEN.split('internal static class GeneratedEditorPart',1)[1]
        for token in ['"CompileParts"','typeof(UrlDir.UrlConfig[])','new object[]{new[]{source}}','db.databaseModel.Add(model)','db.databaseModelFiles.Add(modelFile)','configFile.AddConfig(config)','db.ExistsModel(url+"/model")','db.databaseModel.Remove(model)']:
            self.assertIn(token,reg)
        for token in ['CompileAll','StartLoad()','ClearAll()']:
            self.assertNotIn(token,reg)
    def test_grey_texture_and_convex_sections(self):
        for source in [GEN,EXPORT]:
            self.assertIn('new Color(.74f,.74f,.74f,1)',source)
        self.assertIn('geometry.Visual.ToMesh(true)',GEN)
        self.assertIn('foreach(var section in geometry.Colliders)',GEN)
        self.assertIn('collider.convex=true;collider.sharedMesh=mesh',GEN)
if __name__=='__main__':unittest.main()
