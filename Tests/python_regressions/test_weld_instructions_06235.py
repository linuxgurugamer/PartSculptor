"""Source contracts for the disk-backed welding instructions tab."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
S = (ROOT / "PartSculptor/MorphedPartExporter.cs").read_text()
GUIDE = ROOT / "GameData/PartSculptor/PluginData/WeldingInstructions.md"
RENDER = S.split("static string FormatWeldInstructionInline(", 1)[1].split("static void DrawWeldModWarnings(", 1)[0]

class WeldInstructions(unittest.TestCase):
    def test_tab_order_and_initial_screen(self):
        self.assertIn('enum WeldTab { Instructions, ModWarnings, PartSelection,', S)
        self.assertIn('WeldTabLabels = { "Instructions", "Mod Warnings", "Part Selection",', S)
        self.assertIn('weldTab = WeldTab.Instructions;', S)
        self.assertIn('weldTab = weldVisibleTabs[0];', S)
        self.assertIn('if (weldTab == WeldTab.Instructions) DrawWeldInstructions(wrap);', S)
        self.assertIn('int tabRows = (tabLabels.Length + tabColumns - 1) / tabColumns;', S)

    def test_file_included_and_tab_sequence(self):
        self.assertTrue(GUIDE.is_file())
        guide = GUIDE.read_text()
        headings = [line for line in guide.splitlines() if line.startswith("## ")]
        self.assertEqual(headings, ["## 1. Mod Warnings", "## 2. Part Selection", "## 3. Weld Options",
            "## 4. Modules", "## 5. Warnings", "## 6. Errors", "## 7. Fuel Switch Configs",
            "## 8. Weld", "## After Welding"])
        self.assertIn("Export welded part", guide)
        self.assertIn("Advanced mode (show modules for each selected part)", guide)

    def test_load_on_layout_and_refresh_on_entry(self):
        self.assertIn('WeldingInstructionsFile = "GameData/PartSculptor/PluginData/WeldingInstructions.md"', S)
        self.assertIn('Path.Combine(KSPUtil.ApplicationRootPath, WeldingInstructionsFile)', RENDER)
        self.assertIn('File.ReadAllLines(path, Encoding.UTF8)', RENDER)
        self.assertIn('Event.current.type == EventType.Layout && weldInstructionLines == null', RENDER)
        self.assertIn('if (weldTab == WeldTab.Instructions) weldInstructionLines = null;', S)
        self.assertIn('weldTabScroll[(int)weldTab] = GUILayout.BeginScrollView', S)

    def test_basic_markdown_and_fallback(self):
        self.assertIn(r'Regex.Match(line, @"^(#{1,6})\s+(.+)$")', RENDER)
        self.assertIn('"<b>$1</b>"', RENDER)
        self.assertIn('"<i>$1</i>"', RENDER)
        self.assertIn('"• "', RENDER)
        self.assertIn('richText = true', RENDER)
        self.assertIn('line.Heading == 1 ? title : line.Heading > 1 ? heading : body', RENDER)
        self.assertIn('Welding instructions file is empty:', RENDER)
        self.assertIn('Cannot load welding instructions from', RENDER)
        self.assertIn('GUILayout.Label(weldInstructionsError', RENDER)
        self.assertNotIn('failed = true', RENDER)
        self.assertNotIn('weldRevision', RENDER)

if __name__ == "__main__":
    unittest.main()
