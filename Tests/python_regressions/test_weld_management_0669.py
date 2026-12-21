"""Source contracts for welded export management; see manual acceptance checklist."""
import unittest
from pathlib import Path
R = Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE
E = EXPORT_SOURCE
M = (R/'PartSculptor/Welding/UI/WeldedPartsWindow.cs').read_text()
I = (R/'PartSculptor/VesselInspector.cs').read_text()

class WeldManagement0669(unittest.TestCase):
    def test_invalid_name_red_and_disabled(self):
        self.assertIn('style.focused.textColor = Color.red', E)
        self.assertIn('error == null ? GUI.skin.textField : InvalidNameStyle(GUI.skin.textField)', E)
        self.assertIn('GUILayout.Label(error ?? "", InvalidNameStyle(wrap))', E)
        self.assertIn('WeldNameInUse(name)', E)
        self.assertIn('GUI.enabled = enabled && error == null && weldSelection.Count >= 2', E)
    def test_centered_amber_completion_and_confirmation(self):
        c = E.split('static void DrawWeldComplete(int id)',1)[1].split('static GUIStyle InvalidNameStyle(',1)[0]
        for token in ('TextAnchor.MiddleCenter','fontSize = Mathf.Max(20','new Color(1f, 0.75f, 0.05f, 1f)', 'window.height / 2f', 'if (!confirmRestart)', 'Confirm restart', 'Cancel', 'Save your craft first'):
            self.assertIn(token,c)
        self.assertLess(c.index('if (!confirmRestart)'),c.index('WeldedPartsWindow.RestartGame()'))
    def test_management_entry_points(self):
        self.assertIn('WeldedPartsWindow.Open()', E)
        self.assertIn('WeldedPartsWindow.Open()', I)
        self.assertIn('Welding/UI/WeldedPartsWindow.cs', (R/'PartSculptor/PartSculptor.csproj').read_text().replace(chr(92), '/'))
        self.assertIn('0x51434A', M)
    def test_only_verified_exports_are_listed(self):
        read = M.split('static Entry ReadEntry(',1)[1].split('static void CheckTree(',1)[0]
        for token in ('Path.GetDirectoryName(folder), root','IsLink(folder)', '"part.cfg"','"model.mu"','cfg.GetValue("name") != name','module.GetValue("name") == "Welded"','PartExportPaths.WeldExportUrl(name, folder) + "/model"'):
            self.assertIn(token,read)
    def test_deletion_revalidates_and_requires_confirmation(self):
        delete = M.split('void Delete(Entry entry)',1)[1].split('void OnDestroy()',1)[0]
        self.assertLess(delete.index('ReadEntry(root, entry.Folder)'),delete.index('Directory.Delete(current.Folder, true)'))
        self.assertLess(delete.index('CheckTree(current.Folder)'),delete.index('Directory.Delete(current.Folder, true)'))
        self.assertIn('FileAttributes.ReparsePoint', M)
        self.assertIn('else Delete(pendingDelete);', M)
        self.assertIn('Confirm delete', M)
        self.assertIn('Existing craft or saves', M)
    def test_restart_waits_before_launch_and_does_not_kill(self):
        for token in ('WaitForExit(120000)','Start-Process -FilePath','while kill -0','[ $i -ge 120 ]','exec \\"$PS_RESTART_EXE\\"','start.UseShellExecute = false','Process.Start(start)','Application.Quit()'):
            self.assertIn(token,M)
        self.assertLess(M.index('Process.Start(start)'),M.index('Application.Quit()'))
        self.assertNotIn('.Kill()',M)
    def test_disclaimer_and_literal_url(self):
        for token in ('This part was welded with GURU tools. Use at your own risk.', 'just right and is trained', "don't play well", 'and send us a bug report!', r'\\GameData\\PartSculptor\\ExportedPart\\VAB', 'https://github.com/linuxgurugamer/PartSculptor/issues/new', 'internal const string WeldIssueUrl = "https://github.com/linuxgurugamer/PartSculptor/issues/new";', 'text.Contains(WeldDescriptionNotice)', 'WeldDescription(ResolveDisplayText(first.GetValue("description")))', 'return AddWeldReport(EnsureWeldDescription(text), plan'):
            self.assertIn(token,E)
        self.assertEqual(E.count('internal const string WeldIssueUrl ='), 1)
        self.assertIn('WeldIssueUrl +', E)
        self.assertNotIn('Replace(WeldIssueUrl, WeldIssueUrl)', E)
        self.assertNotIn('part.description.Replace(', M)
