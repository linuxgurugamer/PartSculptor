"""Offline contracts for the developer-only welding notice marker."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
E = (ROOT / 'PartSculptor/MorphedPartExporter.cs').read_text()
BODY = E.split('static bool HasWeldIntroAcknowledgment()', 1)[1].split('static void AcknowledgeWeldIntro()', 1)[0]

class WeldIntroDebug(unittest.TestCase):
    def test_marker_checked_in_mod_root(self):
        self.assertIn('return weldIntroAcknowledged || File.Exists(Path.Combine(', BODY)
        self.assertIn('Path.Combine(KSPUtil.ApplicationRootPath, "GameData/PartSculptor"), "debug.txt"', BODY)
        self.assertNotIn('weldIntroAcknowledged =', BODY)
        self.assertFalse((ROOT / 'GameData/PartSculptor/debug.txt').exists())

    def test_open_and_export_share_gate(self):
        opened = E.split('internal static void OpenWeld(', 1)[1].split('static List<Part> SelectedWeldParts', 1)[0]
        validate = E.split('static void ValidateWeldWarning()', 1)[1].split('static void OpenPreview()', 1)[0]
        self.assertIn('if (!HasWeldIntroAcknowledgment())', opened)
        self.assertIn('if (!HasWeldIntroAcknowledgment())', validate)
        self.assertIn('&& !confirmWeldWarning)', validate)
        self.assertNotIn('debug.txt', validate)
