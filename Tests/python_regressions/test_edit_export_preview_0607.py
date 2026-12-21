"""Source contracts for the editable export preview; Unity/KSP runtime checks are manual."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE
SRC = EXPORT_SOURCE
from weld_sources import FILES
WINDOW = FILES['MorphedPartExportWindow']
PREVIEW = WINDOW.split('static void DrawPreview(int id)', 1)[1].split('static void Draw(int id)', 1)[0]
EXPORT = SRC.split('internal static string Export(Part part', 1)[1].split('internal static string BuildConfigText', 1)[0]
from weld_sources import ROOT as source_dir
VALIDATE = ''.join((source_dir / f).read_text() for f in ('Export/PartExportValidator.cs', 'Export/Morphed/MorphedPartValidator.cs', 'Export/GeneratedPartValidator.cs'))

class EditExportPreview0607(unittest.TestCase):
    def test_separate_scrollable_window_and_fixed_buttons(self):
        self.assertIn('GUI.Button(previewRect, "Preview config")', WINDOW)
        self.assertIn('ClickThruBlocker.GUIWindow(PreviewWindowId, previewWindow, DrawPreview', WINDOW)
        self.assertIn('Event.current.type == EventType.Layout && requestedPreview.HasValue', WINDOW)
        editor = FILES['ExportConfigPreview']
        self.assertIn('previewText = GUI.TextArea', editor)
        self.assertIn('GUI.BeginScrollView', editor)
        self.assertIn('richText = false', (ROOT/'PartSculptor/RegisterToolbar.cs').read_text())
        for label in ('Reset to generated', 'Save', 'Cancel'):
            self.assertIn('"'+label+'"', editor.split('GUI.EndScrollView();',1)[1])

    def test_shared_config_generator_no_preview_writes(self):
        preview = SRC.split('internal string PreviewExportConfig',1)[1].split('internal string ExportCurrentPart',1)[0]
        self.assertIn('PrepareExport(plan, out mass, out cost)', preview)
        self.assertIn('MorphedPartExporter.BuildConfigText(part, name, plan, mass, cost)', preview)
        self.assertIn('BuildConfigText(part, name, plan, mass, dryCost)', EXPORT)
        self.assertIn('ConfigNode cfg = BuildConfig(part, name, plan, mass, dryCost);', SRC)
        self.assertIn('ApplySavedSculptedFuel(part, cfg, name);', SRC)
        self.assertIn('WriteConfigNode(text, cfg, 0);', SRC)
        for method in (preview, PREVIEW):
            self.assertNotIn('File.Write', method)
            self.assertNotIn('Directory.CreateDirectory', method)
            self.assertNotIn('ExportCurrentPart(', method)

    def test_save_and_cancel_are_transactional(self):
        cancel = PREVIEW.split('if (action == PreviewAction.Cancel)', 1)[1].split('return;', 1)[0]
        self.assertIn('requestedPreview = false;', cancel)
        self.assertNotIn('editedConfig =', cancel)
        self.assertIn('previewText = editedConfig ?? generated;', WINDOW)
        reset = PREVIEW.split('if (action == PreviewAction.Reset)', 1)[1].split('return;', 1)[0]
        self.assertNotIn('editedConfig =', reset)
        self.assertIn('previewText = previewBaseline = generated;', reset)
        self.assertLess(PREVIEW.index('MorphedPartValidator.Validate(previewText, partName)'), PREVIEW.index('editedConfig = MorphedPartExporter.StripExcludedExportModules'))
        self.assertIn('editBaseline = previewBaseline;', PREVIEW)
        self.assertIn('requestedPreview = false;', PREVIEW.split('editBaseline = previewBaseline;',1)[1])

    def test_saved_text_written_verbatim_after_validation(self):
        self.assertIn('owner.ExportCurrentPart(partName, plan, editedConfig, editBaseline)', WINDOW)
        self.assertIn('string.Equals(configText, editBaseline, StringComparison.Ordinal)', EXPORT)
        self.assertLess(EXPORT.index('MorphedPartValidator.Validate(editedConfig, name)'), EXPORT.index('Directory.CreateDirectory(parent)'))
        self.assertIn('configText = editedConfig;', EXPORT)
        self.assertIn('WriteLocalizedPartConfig(temporary, name, configText, displayTitle, displayDescription)', EXPORT)
        self.assertLess(EXPORT.index('WriteLocalizedPartConfig'), EXPORT.index('Directory.Move(temporary, destination)'))

    def test_validation_protects_export_identity_and_baked_model(self):
        for fragment in ('ConfigNode.Parse(text)', 'depth != 0', 'parts.Length != 1',
                         'cfg.GetValue("name") != name', 'models.Length != 1',
                         'directory + "/" + name + "/model"', 'scale != 1d',
                         'PartExportPolicy.IsBaked(type)', 'markers > 1', '!(mass > 0)'):
            self.assertIn(fragment, VALIDATE)

    def test_session_cleanup_and_stale_baseline(self):
        self.assertIn('ClearPreview();', WINDOW.split('internal static void Open(',1)[1].split('static void FitWindowToScreen',1)[0])
        self.assertIn('owner = null;', WINDOW.split('internal static void Close()',1)[1].split('static void ClearPreview()',1)[0])
        self.assertIn('editedConfig = editBaseline = null;', WINDOW)
        self.assertIn('string.Equals(generated, previewBaseline, StringComparison.Ordinal)', PREVIEW)
        self.assertIn('string.Equals(configText, editBaseline, StringComparison.Ordinal)', EXPORT)
