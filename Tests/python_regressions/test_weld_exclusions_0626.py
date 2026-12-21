"""Source contracts; real PartModule/GUI behavior requires KSP 1.12."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE
SRC = EXPORT_SOURCE
import re
CFG = (ROOT/'GameData/PartSculptor/Rules.cfg').read_text()
MODULE = re.findall(r'module(?:Pattern)? = ([^\s]+)\s+action = Exclude',CFG)
PATH = re.findall(r'path = ([^\s]+)\s+action = Exclude', CFG)
RULES = (ROOT/'PartSculptor/Welding/WeldRules.cs').read_text()
REASON = SRC.split('internal static string WeldExclusionReason(',1)[1].split('internal static HashSet<Part> ConnectedWeldParts(',1)[0]
CONN = SRC.split('internal static HashSet<Part> ConnectedWeldParts(',1)[1].split('internal enum WeldFeatures',1)[0]
OPEN = SRC.split('internal static void OpenWeld(',1)[1].split('static List<Part> SelectedWeldParts(',1)[0]
from weld_sources import method
DRAW = SRC.split('static void DrawWeld(',1)[1].split('internal static void Open(',1)[0]
DRAW += method(SRC, 'static void DrawPartSelection(')
PREP = SRC.split('static List<WeldSource> PrepareWeld(',1)[1].split('static Vector3 WeldPoint',1)[0]
class WeldExclusions0626(unittest.TestCase):
    def test_module_coverage(self):
        for name in ('ModuleRobotic','ModuleRobotArmScanner','BaseServo','ModuleIRServo','MuMechToggle','MuMechServo','IRServo','Procedural','ModuleProcedural','WingProcedural','ProceduralWing','ModulePartSculptorDoor'):
            self.assertIn(name, [m.strip('*') for m in MODULE])
        self.assertIn('type.BaseType', RULES)
        self.assertNotIn('ModulePartSculptor', MODULE)
    def test_path_coverage_and_config_fallback(self):
        for name in ('PartSculptor/GeneratedParts','MagicSmokeIndustries','InfernalRobotics','ProceduralParts','ProceduralFairings','B9_Aerospace_ProceduralWings','SquadExpansion/Serenity/Parts/Robotics'):
            self.assertIn(name, PATH)
        for text in ('candidate.Modules','module.moduleName','type.BaseType','info.partUrl','info.configFileFullName','node.GetValues("name")','config.GetNodes("MODEL")'):
            self.assertIn(text, RULES)
        self.assertNotIn('module.isEnabled', REASON)
    def test_reference_rejected_before_selection(self):
        event = SRC.split('public void WeldParts()',1)[1].split('internal FaceMorphSupport',1)[0]
        self.assertLess(event.index('WeldExclusionReason(part, WeldSettings.DefaultFreezeSolarPanels)'),event.index('OpenWeld(this, part)'))
        self.assertLess(OPEN.index('WeldExclusionReason(anchor, session.FreezeSolarPanels)'),OPEN.index('session.SelectedParts.Add(anchor)'))
        self.assertIn('Settings.screenMessageTime', event)
    def test_blocked_parts_cut_graph_in_both_directions(self):
        for text in ('bool includeExcluded = false','!includeExcluded && WeldExclusionReason(anchor) != null','includeExcluded || WeldExclusionReason(p.parent) == null','includeExcluded || WeldExclusionReason(child) == null'):
            self.assertIn(text, CONN)
        self.assertEqual(SRC.count('ConnectedWeldParts(anchor, vesselParts, true)'),1)
        self.assertIn('ConnectedWeldParts(session.ReferencePart, allowed, true)', SRC)
        self.assertIn('if (p == null || !eligible.Contains(p)) return;', SRC)
        self.assertIn('SelectConnectedWeldParts(session.ReferencePart, eligible, false)', DRAW)
    def test_unselectable_rows_explain_reason(self):
        self.assertIn('!anchor && eligible.Contains(p)', DRAW)
        self.assertIn('WeldExclusionReason(p)', SRC.split('static void RefreshWeldCache()',1)[1].split('static void SelectBranch',1)[0])
        self.assertIn('[Cannot weld: ', SRC)
        self.assertIn('[Not connected through eligible parts]', SRC)
        controls=(ROOT/'PartSculptor/PartSculptorControlsWindow.cs').read_text()
        self.assertNotIn('GUILayout.Button("Weld parts..."', controls)
    def test_export_and_preview_validate_even_static_snapshot(self):
        self.assertLess(PREP.index('WeldExclusionReason(p)'),PREP.index('ConnectedWeldParts(anchor, selected)'))
        self.assertIn('if (exclusion != null)\n                    throw new InvalidOperationException("Cannot weld "',PREP)
        self.assertIn('PrepareWeld(anchor, parts, false, removeFunctionality)', SRC)
        self.assertIn('PrepareWeld(anchor, parts, true, removeFunctionality)', SRC)
