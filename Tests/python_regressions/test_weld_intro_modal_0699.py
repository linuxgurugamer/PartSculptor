"""Offline contracts for the first-use welding acknowledgment."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
E = (ROOT / 'PartSculptor/MorphedPartExporter.cs').read_text()
P = (ROOT / 'PartSculptor/PartSculptor.cs').read_text()
L = (ROOT / 'GameData/PartSculptor/Localization/en-us.cfg').read_text()

class WeldIntroModal(unittest.TestCase):
    def test_first_attempt_precedes_weld_selection(self):
        body = E.split('internal static void OpenWeld(', 1)[1].split('static List<Part> SelectedWeldParts', 1)[0]
        self.assertIn('if (weldIntroOpen) return;', body)
        self.assertLess(body.index('if (!HasWeldIntroAcknowledgment())'), body.index('weldSelection.Add(anchor)'))
        self.assertIn('OpenWeldIntro(module, anchor);\n                return;', body)
        self.assertIn('if (!HasWeldIntroAcknowledgment())', E.split('static void ValidateWeldWarning()', 1)[1].split('static void OpenPreview()', 1)[0])

    def test_modal_center_and_size(self):
        body = E.split('static void DrawWeldIntro()', 1)[1].split('static void DrawWeldIntroContent(', 1)[0]
        for dimension in ('width', 'height'):
            self.assertIn('Screen.' + dimension + ' * .65f', body)
        self.assertIn('new Rect((Screen.width - w) * .5f, (Screen.height - h) * .5f, w, h)', body)
        self.assertIn('GUI.ModalWindow(WeldIntroWindowId', body)
        self.assertNotIn('DragWindow', body)
        self.assertIn('GUI.skin = ScaleUserSettings.WindowSkin(old)', body)

    def test_toggle_footer_and_continue(self):
        body = E.split('static void DrawWeldIntroContent(', 1)[1].split('const float PreferredWidth', 1)[0]
        self.assertIn('GUI.BeginScrollView', body)
        self.assertIn('richText = true', body)
        self.assertLess(body.index('GUI.EndScrollView();'), body.index('weldIntroChecked = GUI.Toggle'))
        self.assertIn('GUI.enabled = enabled && canAcknowledge && weldIntroChecked && !weldIntroContinue;', body)
        self.assertIn('(weldIntroWindow.width - okWidth) * .5f', body)
        self.assertLess(body.index('if (GUI.Button'), body.index('AcknowledgeWeldIntro();'))
        self.assertIn('weldIntroContinue = true;', body)
        draw = E.split('internal static void DrawFor(', 1)[1].split('static void ApplyRequestedConfigSource()', 1)[0]
        self.assertIn('!weldIntroContinue || Event.current.type != EventType.Layout', draw)
        self.assertIn('Part anchor = weldIntroAnchor;\n                CloseWeldIntro();', draw)
        self.assertIn('OpenWeld(module, anchor);', draw)

    def test_session_only_and_cleanup(self):
        self.assertIn('static bool weldIntroAcknowledged, weldIntroOpen;', E)
        self.assertNotIn('WeldAcknowledgment.cfg', E)
        self.assertNotIn('weldIntroLoaded', E)
        self.assertFalse((ROOT / 'GameData/PartSculptor/PluginData/WeldAcknowledgment.cfg').exists())
        accept = E.split('static void AcknowledgeWeldIntro()', 1)[1].split('static string LocalizedWeldIntro', 1)[0]
        self.assertIn('weldIntroAcknowledged = true;', accept)
        self.assertEqual(E.count('weldIntroAcknowledged ='), 1)
        for disk_api in ('File.', 'Directory.', 'ConfigNode', 'PlayerPrefs'):
            self.assertNotIn(disk_api, accept)
        self.assertIn('InputLockManager.SetControlLock(WeldIntroLockId);', E)
        self.assertIn('InputLockManager.RemoveControlLock(WeldIntroLockId);', E)
        self.assertIn('if (owner == module && weldIntroOpen) CloseWeldIntro();', E)
        self.assertIn('MorphedPartExportWindow.CloseWeldIntroFor(this);', P.split('void OnDisable()',1)[1])
        self.assertIn('MorphedPartExportWindow.CloseFor(this);', P.split('void OnDestroy()',1)[1])

    def test_localized_text(self):
        body = next(line.split(' = ', 1)[1] for line in L.splitlines() if '#PartSculptor_WeldIntro_Body =' in line)
        self.assertNotIn('//', body)  # would truncate the ConfigNode value
        decoded = body.replace('[[slash]]','/').replace('[[backslash]]','\\').replace(r'\n','\n')
        self.assertIn('<bold>PartSculptor</bold> is a part-scaling', decoded)
        self.assertIn('<bold>Weld parts...</bold>', decoded)
        self.assertIn('Any parts make with this ALPHA release', decoded)
        self.assertIn('\nhttps://github.com/linuxgurugamer/PartSculptor/issues/new\n', decoded)
        self.assertIn(r'\GameData\PartSculptor\ExportedPart\VAB', decoded)
        self.assertTrue(decoded.endswith('Bug reports will need the welded part (zipped up), as well as the Player.log'))
        self.assertIn('#PartSculptor_WeldIntro_Acknowledge = Select this toggle to acknowledge reading this', L)
        for key in ('Title', 'Body', 'Acknowledge', 'OK'):
            self.assertIn('LocalizedWeldIntro("#PartSculptor_WeldIntro_' + key + '")', E)
        self.assertIn('.Replace("<bold>", "<b>").Replace("</bold>", "</b>")', E)
