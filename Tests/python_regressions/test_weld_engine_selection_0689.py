"""Source integration checks for engine-aware selection; see manual editor cases."""
import unittest
from pathlib import Path
from weld_sources import method, EXPORT_SOURCE
SRC = EXPORT_SOURCE

def section(start, end):
    return SRC.split(start, 1)[1].split(end, 1)[0]

CACHE = section('static void RefreshWeldCache()', 'static string SelectedWeldEngineIdentity()')
IDENTITY = section('static string SelectedWeldEngineIdentity()', 'static void SelectBranch(')
BULK = section('static void SelectConnectedWeldParts(', 'static void UpdateWeldSelection(')
UPDATE = section('static void UpdateWeldSelection(', 'static string WeldConfigBasis()')
DRAW = method(SRC, 'static void DrawWeld(') + method(SRC, 'static void DrawPartSelection(')

class WeldEngineSelection0689(unittest.TestCase):
    def test_cache_reuses_final_identity_and_clears(self):
        self.assertIn('WeldedPartExporter.WeldEngineConfigIdentity(candidate,', CACHE)
        self.assertIn('candidate.partInfo.partConfig', CACHE)
        self.assertIn('if (identity != null) weldEngineIdentities[candidate] = identity;', CACHE)
        self.assertIn('weldEngineIdentities.Clear();', section('static void ClearWeldCache()', 'internal static void OpenWeld('))
        self.assertNotIn('WeldEngineConfigIdentity(', DRAW)

    def test_reference_preferred_and_no_engine_unlocks(self):
        self.assertIn('session.SelectedParts.Contains(session.ReferencePart)', IDENTITY)
        self.assertIn('session.SelectedParts.Contains(candidate)', IDENTITY)
        self.assertIn('return null;', IDENTITY)
        self.assertIn('selectedIdentity == null || !weldEngineIdentities.TryGetValue(p, out identity)', IDENTITY)
        self.assertIn('StringComparison.Ordinal', IDENTITY)
        self.assertLess(UPDATE.index('ConnectedWeldParts(session.ReferencePart, session.SelectedParts, true)'), UPDATE.index('SelectedWeldEngineIdentity()'))
        self.assertIn('weldIncompatibleEngines.Clear();', UPDATE)
        self.assertIn('if (!CompatibleWeldEngine(candidate, selectedEngine)) weldIncompatibleEngines.Add(candidate);', UPDATE)

    def test_rows_disable_additions_but_allow_removal(self):
        self.assertIn('weldIncompatibleEngines.Contains(p)', DRAW)
        self.assertIn('(wasSelected || (!incompatible && weldFrontier.Contains(p)))', DRAW)
        self.assertIn('[Different engine]', DRAW)
        self.assertIn('if (selected) session.SelectedParts.Add(p); else session.SelectedParts.Remove(p);', DRAW)
        self.assertEqual(DRAW.count('UpdateWeldSelection(previousSelection);'), 2)

    def test_bulk_buttons_use_same_connected_filter(self):
        self.assertIn('if (all) SelectConnectedWeldParts(session.ReferencePart, eligible, false);', DRAW)
        self.assertIn('SelectConnectedWeldParts(p, eligible, true);', SRC)
        self.assertIn('string identity = SelectedWeldEngineIdentity();', BULK)
        self.assertLess(BULK.index('if (!CompatibleWeldEngine(current, identity)) continue;'), BULK.index('session.SelectedParts.Add(current);'))
        self.assertLess(BULK.index('if (identity == null) weldEngineIdentities.TryGetValue(current, out identity);'), BULK.index('foreach (Part child in current.children)'))
        self.assertIn('!descendantsOnly && parent != null && eligible.Contains(parent)', BULK)
        self.assertIn('child.parent == current && eligible.Contains(child)', BULK)
        self.assertIn('if (weldEngineError != null) return;', BULK)
        self.assertNotIn('session.SelectedParts.UnionWith(eligible)', DRAW)

    def test_final_validation_remains_independent(self):
        self.assertIn('WeldEngineSelectionError(EffectiveWeldSelection(), WeldExclusions)', UPDATE)
        self.assertIn('if (weldEngineError != null) RecordDiagnostic("red:engine"', DRAW)
        self.assertIn('acknowledged && draft.CanExport', DRAW)
        self.assertIn('WeldEngineSelectionError(parts, ignoredInstances);', SRC)
        self.assertIn('ValidateWeldEngineConfigs(result);', SRC)

if __name__ == '__main__': unittest.main()
