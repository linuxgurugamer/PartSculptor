"""Source checks for manual diagnostic exports. See WeldPlanWindows.md for KSP cases."""
import unittest
from weld_sources import FILES, ROOT, method

REPORT = (ROOT / 'Welding/WeldPlanReport.cs').read_text()
WINDOW = FILES['WeldWindow']
BUTTON = WINDOW.split('GUILayout.Button("Preview Weld Report"', 1)[0].rsplit('if (weldTab == WeldTab.Weld)', 1)[1]
PREVIEW = WINDOW.split('sealed class WeldReportPreview', 1)[1].split('static void OpenPreview()', 1)[0]


class WeldReport715(unittest.TestCase):
    def test_report_on_weld_tab_even_when_invalid(self):
        self.assertNotIn('Save Weld Report', WINDOW)
        self.assertNotIn('Section.Advanced', BUTTON)
        for guard in ('draft == reviewedPlan', 'draft.SessionRevision == session.Revision',
                      'draft.State != WeldPlanState.Stale', '!weldCacheDirty', '!weldModulesDirty'):
            self.assertIn(guard, BUTTON)
        self.assertNotIn('CanExport', BUTTON)
        self.assertIn('reportPreview = new WeldReportPreview(draft)', WINDOW)
        self.assertIn('GUI.enabled = reportEnabled;', WINDOW)

    def test_preview_snapshot_and_close(self):
        self.assertIn('report = WeldPlanReport.Format(draft);', PREVIEW)
        self.assertIn('GUI.BeginScrollView', PREVIEW)
        self.assertIn('for (int i = first; i < end; i++)', PREVIEW)
        self.assertIn('requestedPreview = false;', PREVIEW)
        self.assertIn('if (!previewOpen) reportPreview = null;', WINDOW)
        for token in ('GUI.TextArea', 'ClearPreview()', 'session.', 'GetPlan(', 'previewText', 'WeldedPartExporter.Export('):
            self.assertNotIn(token, PREVIEW)
        self.assertIn('reportPreview.Draw', WINDOW)

    def test_only_save_writes_displayed_text(self):
        self.assertEqual(WINDOW.count('WeldPlanReport.Save('), 1)
        self.assertLess(PREVIEW.index('"Save"'), PREVIEW.index('WeldPlanReport.Save(report)'))
        save = method(REPORT, 'internal static string Save(string report)')
        self.assertIn('writer.Write(report)', save)
        self.assertNotIn('Format(', save)

    def test_non_overwriting_save(self):
        save = method(REPORT, 'internal static string Save(')
        for marker in ('KSPUtil.ApplicationRootPath, "Logs", "PartSculptor"', 'Directory.CreateDirectory',
                       'WeldReport_', 'FileMode.CreateNew', 'new UTF8Encoding(false)', 'return path;'):
            self.assertIn(marker, save)
        self.assertNotIn('PartName', save)
        self.assertNotIn('DateTime', REPORT.replace(save, ''))

    def test_counters_and_groups(self):
        for marker in ('PARTSCULPTOR WELD REPORT', 'Part Name = ', 'Reference Part = ', 'EXCLUSIONS',
                       'p => p.Selected', 'p => p.Included', 'part.Reason', 'WeldPartAction.Exclude',
                       'WeldModuleAction.Retain', 'WeldModuleAction.Merge', 'WeldModuleAction.Remove',
                       'FINAL CONFIG MODULES', 'row.Final', 't.Include', 'GroupBy(t => t.TransformGroup',
                       'plan.Effects.OrderBy', 'effect.OutputName', 'module.OriginalModuleIndex'):
            self.assertIn(marker, REPORT)

    def test_validation_matches_window_and_includes_details(self):
        summary = method(REPORT, 'static void Validation(')
        for marker in ('plan.ReviewErrorCount', 'plan.WarningCount', 'plan.Diagnostics', 'item.AffectedParts',
                       'item.AffectedModules', 'item.Code', 'item.Message', 'item.SuggestedAction',
                       'plan.CanExport ? "READY TO EXPORT"', 'PENDING DECISION'):
            self.assertIn(marker, summary)
        self.assertNotIn('showAdvancedWeldWarnings', summary)
        self.assertNotIn('plan.ReportWarnings', REPORT)
