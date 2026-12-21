"""Source contracts for the connected selection and experimental functional weld."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE
SRC = EXPORT_SOURCE
from weld_sources import method
DRAW = SRC.split('static void DrawWeld(',1)[1].split('internal static void Open(',1)[0]
DRAW += method(SRC, 'static void DrawPartSelection(')
CONN = SRC.split('internal static HashSet<Part> ConnectedWeldParts(',1)[1].split('internal enum WeldFeatures',1)[0]
CFG = SRC.split('static ConfigNode BuildWeldedConfig(',1)[1].split('static string WeldedText',1)[0]
PREP = SRC.split('static List<WeldSource> PrepareWeld(',1)[1].split('static Vector3 WeldPoint',1)[0]
class ConnectedFunctionalWeld0609(unittest.TestCase):
    def test_connected_graph_uses_reciprocal_links_and_allowed_set(self):
        for token in ('!allowed.Contains(anchor)', 'p.parent.children.Contains(p)', 'allowed.Contains(p.parent)', 'child.parent == p', 'allowed.Contains(child)', 'reached.Add(child)'):
            self.assertIn(token, CONN)
        self.assertIn('ConnectedWeldParts(anchor, selected)', PREP)
    def test_selection_frontier_prunes_disconnected_branches(self):
        for token in ('(wasSelected || (!incompatible && weldFrontier.Contains(p)))', 'SelectBranch(session.ReferencePart, eligible)', 'UpdateWeldSelection(previousSelection)', 'SelectConnectedWeldParts(session.ReferencePart, eligible, false)'):
            self.assertIn(token, DRAW)
        self.assertIn('session.SelectedParts.IntersectWith(WeldedPartExporter.ConnectedWeldParts(session.ReferencePart, session.SelectedParts, true))', SRC)
    def test_functionality_retained_by_default_warning_acknowledged(self):
        self.assertIn('session.RemoveFunctionality = false;', SRC)
        self.assertIn('bool hasFunctionality = weldFeatures != WeldFeatures.None;', DRAW)
        self.assertIn('GetWeldFeatures(session.SelectedParts)', SRC)
        self.assertIn('I understand the weld warning', DRAW)
        self.assertIn('(!hasFunctionality || confirmWeldWarning)', DRAW)
        self.assertIn('session.Invalidate(); confirmWeldWarning = false;', DRAW)
    def test_copy_config_modules_and_single_iva(self):
        for token in ('if (!removeFunctionality)', 'crewCapacity += p.CrewCapacity;', 'cfg.AddNode(Copy(module.OutputConfig));', 'if (retainedIVA == null)', 'retainedIVA = Copy(iva); break;', 'if (retainedIVA != null) cfg.AddNode(retainedIVA);'):
            self.assertIn(token, CFG)
        self.assertNotIn('AddValue("name", "ExcludePartSculptor")', CFG)
        self.assertNotIn('AddValue("PartSculptorBakedExport"', CFG)
    def test_retained_modifiers_not_baked_twice(self):
        self.assertIn('RetainedWeldModules(p, removeFunctionality)', PREP)
        self.assertIn('!m.isEnabled || retained.Contains(m)', PREP)
        self.assertIn('if (removeFunctionality) return retained;', SRC)
        self.assertIn('m.moduleName == type && retained.Add(m)', SRC)
    def test_preview_export_share_mode_and_keep_interaction_colliders(self):
        self.assertIn('BuildWeldedConfigText(session.ReferencePart, SelectedWeldParts(), session.PartName, session.RemoveFunctionality)', SRC)
        self.assertIn('WeldedPartExporter.Export(fresh)', SRC)
        self.assertIn('WeldedText(PrepareWeld(anchor, parts, false, removeFunctionality), name, removeFunctionality)', SRC)
        self.assertIn('new StaticMuWriter(anchor, gameData, temporary, true, removeFunctionality, null)', SRC)
        self.assertIn('if (trigger && removeIVA)', SRC)
