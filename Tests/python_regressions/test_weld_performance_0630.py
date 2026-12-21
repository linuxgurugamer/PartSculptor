"""Source contracts for removing repeated weld graph and config scans from IMGUI."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE
SRC = EXPORT_SOURCE
MAIN = (ROOT/'PartSculptor/PartSculptor.cs').read_text()
from weld_sources import method
DRAW = SRC.split('static void DrawWeld(',1)[1].split('internal static void Open(',1)[0]
DRAW += method(SRC, 'static void DrawPartSelection(')
CACHE = SRC.split('static void RefreshWeldCache()',1)[1].split('static void SelectBranch(',1)[0]
UPDATE = SRC.split('static void UpdateWeldSelection(',1)[1].split('static string WeldConfigText()',1)[0]
DISPATCH = SRC.split('internal static void DrawFor(',1)[1].split('static void ApplyRequestedConfigSource',1)[0]
class WeldPerformance0630(unittest.TestCase):
    def test_idle_draw_does_not_recheck_configs_or_walk_graph(self):
        for token in ('WeldExclusionReason(', 'ConnectedWeldParts(', 'HasWeldFunctionality(', 'session.Candidates.IndexOf(', 'RefreshWeldCache('):
            self.assertNotIn(token, DRAW)
        self.assertIn('weldFrontier.Contains(p)', DRAW)
        self.assertIn('weldRowLabels[i]', DRAW)
        self.assertIn('bool hasFunctionality = weldFeatures != WeldFeatures.None;', DRAW)
    def test_selection_rebuilds_only_on_user_changes(self):
        self.assertEqual(DRAW.count('UpdateWeldSelection(previousSelection);'), 2)
        self.assertIn('if (branch || all || clear)', DRAW)
        self.assertIn('if (changed)', DRAW)
        self.assertIn('bool changed = GUI.enabled && selected != wasSelected;', DRAW)
        self.assertIn('session.SelectedParts.IntersectWith(weldEligible)', UPDATE)
        self.assertIn('ConnectedWeldParts(session.ReferencePart, session.SelectedParts, true)', UPDATE)
        self.assertIn('!previousSelection.SetEquals(session.SelectedParts) || engineError != weldEngineError', UPDATE)
    def test_refresh_filters_before_graph_traversal(self):
        self.assertEqual(CACHE.count('WeldExclusionReason(p)'), 1)
        self.assertIn('if (exclusion == null) allowed.Add(p)', CACHE)
        self.assertIn('ConnectedWeldParts(session.ReferencePart, allowed, true)', CACHE)
        self.assertIn('!vesselParts.Contains(p)', CACHE)
        self.assertIn('indices.TryGetValue(p.parent, out parentIndex)', CACHE)
        self.assertIn('UpdateWeldSelection(previousSelection)', CACHE)
    def test_coalesced_layout_refresh_and_fallback(self):
        self.assertIn('Event.current.type == EventType.Layout', DISPATCH)
        self.assertIn('now >= nextWeldRefresh || (weldCacheDirty && now >= nextWeldDirtyRefresh)', DISPATCH)
        self.assertIn('WeldRefreshInterval = 1f, WeldDirtyRefreshInterval = 0.2f', SRC)
        self.assertIn('weldCacheDirty = false;', CACHE)
        self.assertIn('nextWeldRefresh = now + WeldRefreshInterval;', CACHE)
        self.assertIn('nextWeldDirtyRefresh = now + WeldDirtyRefreshInterval;', CACHE)
        for method in ('OnAnyEditorShipModified(ShipConstruct ship)', 'OnAnyEditorPartPlaced(Part placed)'):
            self.assertIn('WeldedPartExportWindow.MarkWeldDirty();', MAIN.split('static void '+method,1)[1].split('\n        }',1)[0])
    def test_cache_cleanup_and_stable_removed_row(self):
        clear = SRC.split('static void ClearWeldCache()',1)[1].split('internal static void OpenWeld',1)[0]
        for token in ('session.Candidates.Clear()', 'session.SelectedParts.Clear()', 'weldRowLabels.Clear()', 'weldEligible.Clear()', 'weldFrontier.Clear()'):
            self.assertIn(token, clear)
        self.assertIn('owner = null; ClearPreview(); ClearWeldCache();', DRAW)
        self.assertIn('if (owner == module) { owner = null; ClearPreview(); ClearWeldCache(); }', SRC)
        self.assertIn('weldRowLabels.Add("(Removed part; reopen dialog)")', CACHE)
        self.assertNotIn('if (p == null) { GUILayout.Label', DRAW)
    def test_actions_still_check_live_parts(self):
        self.assertIn('ValidateWeldWarning();', DRAW)
        self.assertIn('ValidateWeldWarning();', SRC)
        prep = SRC.split('static List<WeldSource> PrepareWeld(',1)[1].split('static Vector3 WeldPoint',1)[0]
        self.assertIn('WeldExclusionReason(p)', prep)
        self.assertIn('ConnectedWeldParts(anchor, selected)', prep)
        self.assertIn('vessel.Contains(p)', prep)
