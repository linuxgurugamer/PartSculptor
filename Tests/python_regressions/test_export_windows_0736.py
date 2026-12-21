"""Window ownership, independent editor state and routing."""
import re
import unittest
from weld_sources import FILES, WELD_FILES, class_sources, method

SINGLE = FILES['MorphedPartExportWindow']
WELD = class_sources('WeldedPartExportWindow', WELD_FILES)
EDITOR = FILES['ExportConfigPreview']


class ExportWindows(unittest.TestCase):
    def test_distinct_state_and_ids(self):
        self.assertNotIn('WeldSession', SINGLE)
        self.assertNotIn('session.', SINGLE)
        self.assertNotIn('MorphedPartExporter.', WELD)
        self.assertNotIn('bool welding', WELD)
        ids = re.findall(r'const int (?:Preview)?WindowId = (0x\w+);', SINGLE + WELD)
        self.assertEqual(len(set(ids)), 4)
        for source in (SINGLE, WELD):
            self.assertIn('static ModulePartSculptor owner;', source)
            self.assertIn('static string previewText, previewBaseline, previewStatus;', source)
            self.assertIn('Event.current.type == EventType.Layout && requestedPreview.HasValue', source)
            self.assertIn('ExportConfigPreview.Draw(previewWindow, ref previewText', source)
        self.assertNotIn('session.', EDITOR)

    def test_switching_and_cleanup(self):
        self.assertIn('if (!WeldedPartExportWindow.TryCloseForPartExport()) return;', SINGLE)
        switch = method(WELD, 'internal static bool TryCloseForPartExport(')
        self.assertIn('weldIntroOpen || WeldedRuntimeLoader.Busy', switch)
        self.assertIn('CloseFor(owner)', switch)
        opening = method(WELD, 'internal static void OpenWeld(')
        self.assertLess(opening.index('MorphedPartExportWindow.Close();'), opening.index('OpenWeldIntro('))
        self.assertIn('session != editingSession', WELD)
        for name in ('WeldedPartExportWindow', 'MorphedPartExportWindow'):
            self.assertIn(name + '.DrawFor(this);', FILES['PartSculptor'])
            self.assertEqual(FILES['PartSculptor'].count(name + '.CloseFor(this);'), 2)

    def test_save_and_cancel_are_independent(self):
        for source, validator, commit in [(WELD, 'WeldPlanValidator.ValidateEditedConfig', 'session.EditedConfig = previewText'),
                                           (SINGLE, 'MorphedPartValidator.Validate', 'editedConfig = MorphedPartExporter.StripExcludedExportModules')]:
            save = method(source, 'static void DrawPreview(')
            self.assertLess(save.index('string.Equals(generated, previewBaseline'), save.index(validator))
            self.assertLess(save.index(validator), save.index(commit))
            self.assertIn('PreviewAction.Cancel', save)
        self.assertIn('previewWeldRevision != session.Revision', WELD)
        self.assertIn('session.SavedRevision = session.Revision;', WELD)
        self.assertIn('owner.ExportCurrentPart(partName, plan, editedConfig, editBaseline)', SINGLE)
        self.assertIn('WeldedPartExporter.Export(fresh)', WELD)
