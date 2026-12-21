"""Static integration contracts for facility-specific welded output."""
from weld_sources import WELDED_EXPORT, ROOT as validation_root
import unittest
from pathlib import Path
R = Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_PATHS, EXPORT_SOURCE
E = EXPORT_SOURCE + '\n' + EXPORT_PATHS
L = (R/'PartSculptor/Welding/Runtime/WeldedRuntimeLoader.cs').read_text()
M = (R/'PartSculptor/Welding/UI/WeldedPartsWindow.cs').read_text()

class WeldFacilityFolders(unittest.TestCase):
    def test_editor_and_both_directories(self):
        self.assertIn('WeldExportRoot = "PartSculptor/ExportedPart"', E)
        self.assertIn('EditorDriver.editorFacility == EditorFacility.SPH ? "/SPH" : "/VAB"', E)
        export = WELDED_EXPORT
        for f in ('VAB','SPH'):
            self.assertIn('Directory.CreateDirectory(WeldExportPath(WeldExportRoot + "/'+f+'"))', export)
        self.assertIn('string parent = WeldExportPath(plan.ExportDirectory)', export)
        self.assertIn('Directory.Move(temporary, destination)', export)
    def test_preview_and_model_path(self):
        self.assertIn('"Output: GameData/" + PartExportPaths.WeldExportDirectory', E)
        build = E.split('static ConfigNode BuildWeldedConfig(',1)[1]
        self.assertIn('cfg.AddNode("MODEL").AddValue("model", plan.ExportDirectory + "/" + name + "/model")', build)
        self.assertIn('directory + "/" + name + "/model"', (validation_root / "Export/PartExportValidator.cs").read_text())
        self.assertIn('WeldPlanValidator.ValidateEditedConfig(previewText, session.PartName, session.GetPlan().ExportDirectory)', E)
    def test_runtime_uses_actual_destination_not_current_editor(self):
        register = L.split('IEnumerator Register(string name, string destination)',1)[1]
        self.assertIn('string url = PartExportPaths.WeldExportUrl(name, destination)', register)
        self.assertIn('config.GetNode("MODEL").GetValue("model") != url + "/model"', register)
        self.assertIn('ResolveGeneratedDirectory(database.root, url, destination)', register)
        self.assertIn('RegisterTextures(url, destination)', register)
        resolver = E.split('internal static string WeldExportUrl(',1)[1].split('throw new InvalidOperationException',1)[0]
        self.assertIn('Path.GetFullPath(destination)',resolver)
        self.assertIn('Path.Combine(WeldExportPath(directory), name)',resolver)
        self.assertNotIn('editorFacility',resolver)
    def test_global_names_and_legacy_management(self):
        self.assertIn('new[] { WeldExportRoot + "/VAB", WeldExportRoot + "/SPH", ExportDirectory }',E)
        self.assertIn('Concat(WeldExportDirectories().Select(WeldExportPath))',E)
        self.assertIn('foreach (string directory in PartExportPaths.WeldExportDirectories())',M)
        self.assertIn('PartExportPaths.WeldExportUrl(name, folder) + "/model"',M)
        self.assertIn('string root = entry.Root;',M)
        self.assertIn('CheckTree(current.Folder)',M)
    def test_ordinary_exports_unchanged(self):
        self.assertIn('ExportDirectory = "PartSculptor/Exports"',E)
        single = E.split('internal static string Export(Part part',1)[1].split('internal static string BuildConfigText',1)[0]
        self.assertIn('ParentFor(PartExportKind.Sculpted)',single)
        self.assertIn('MorphedPartValidator.Validate(editedConfig, name)',single)
