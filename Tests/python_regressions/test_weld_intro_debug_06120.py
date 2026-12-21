"""Offline contracts for the developer-only welding notice marker."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE
E = EXPORT_SOURCE
BODY = E.split('static bool HasWeldIntroAcknowledgment()', 1)[1].split('static void AcknowledgeWeldIntro()', 1)[0]

class WeldIntroDebug(unittest.TestCase):
    def test_marker_checked_in_mod_root(self):
        self.assertIn('return WeldSettings.HasIntroAcknowledgment(weldIntroAcknowledged);', BODY)
        policy = (ROOT / 'PartSculptor/Welding/WeldSettings.cs').read_text()
        self.assertIn('if (!RequireIntroAcknowledgment || sessionAcknowledged) return true;', policy)
        self.assertIn('return AllowDebugIntroBypass && File.Exists(Path.Combine(', policy)
        self.assertIn('Path.Combine(KSPUtil.ApplicationRootPath, "GameData/PartSculptor"), "debug.txt"', policy)
        self.assertNotIn('weldIntroAcknowledged =', BODY)
        self.assertFalse((ROOT / 'GameData/PartSculptor/debug.txt').exists())

    def test_open_and_export_share_gate(self):
        opened = E.split('internal static void OpenWeld(', 1)[1].split('static List<Part> SelectedWeldParts', 1)[0]
        validate = E.split('static void ValidateWeldWarning()', 1)[1].split('static void OpenPreview()', 1)[0]
        self.assertIn('if (!HasWeldIntroAcknowledgment())', opened)
        self.assertIn('if (!HasWeldIntroAcknowledgment())', validate)
        self.assertIn('&& !confirmWeldWarning)', validate)
        self.assertNotIn('debug.txt', validate)
