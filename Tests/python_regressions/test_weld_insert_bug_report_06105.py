"""Source checks for insertion-error reporting (not a Unity GUI test)."""
import unittest
from pathlib import Path
R = Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE
E = EXPORT_SOURCE
L = (R/'PartSculptor/Welding/Runtime/WeldedRuntimeLoader.cs').read_text()
D = E.split('static void DrawWeldComplete(int id)',1)[1].split('static GUIStyle InvalidNameStyle',1)[0]
F = L.split('void Finish(Exception failure)',1)[1].split('static bool Installed',1)[0]

class WeldInsertBugReport(unittest.TestCase):
    def test_immediate_insertion_exception(self):
        self.assertIn('weldLiveStartError = "Live loading failed: " + ex.GetBaseException().Message',D)
        self.assertIn('!string.IsNullOrEmpty(weldLiveStartError)',D)
        self.assertIn('[weld-live] insertion start failed: ',D)
        self.assertIn('weldLiveStartError = null;',D)
    def test_async_failure_and_catalog_error(self):
        self.assertIn('!loading && (!inserted || weldLiveLoad.ReportBug)',D)
        self.assertLess(F.index('current.ReportBug = true;'),F.index('if (!compilerStarted && database != null)'))
        self.assertIn('current.ReportBug = true;\n                catalogNote = "Catalog refresh failed;',L)
    def test_report_guidance_and_actual_error_visible(self):
        loc = (R/'GameData/PartSculptor/Localization/en-us.cfg').read_text()
        self.assertIn('#PartSculptor_WeldInsert_BugReport = Please submit a bug report and upload the entire welded part folder (zipped up), along with Player.log.',loc)
        self.assertIn('LocalizedWeldIntro("#PartSculptor_WeldInsert_BugReport")',D)
        self.assertIn('WeldedPartExporter.WeldIssueUrl',D)
        self.assertIn('GUI.BeginScrollView(errorRect, weldLiveErrorScroll',D)
        self.assertIn('instructions, errorStyle)',D)
        self.assertIn('liveMessage, detailStyle)',D)
        self.assertIn('Restart game...',D)
        self.assertIn('"Close"',D)
    def test_reset_between_exports(self):
        self.assertEqual(E.count('completedWeld = null; weldLiveLoad = null;\n            weldLiveStartError = null; weldLiveErrorScroll = Vector2.zero;'),1)
        self.assertIn('WeldedPartExportWindow.TryCloseForPartExport()', E)

if __name__ == '__main__': unittest.main()
