"""Stage 9.1 source contracts. Unity lifetime behavior requires an editor test."""
import unittest
from weld_sources import ROOT, FILES

DATA = ROOT / 'Welding'
BUILD = (DATA / 'WeldPlanBuilder.cs').read_text()
ENTRIES = BUILD.split('static void CreatePartEntries(', 1)[1].split('static WeldSelection ResolveSelection(', 1)[0]
SESSION = (DATA / 'WeldSession.cs').read_text()


class WeldCandidates074(unittest.TestCase):
    def test_every_slot_recorded_before_rejection(self):
        self.assertIn('i < session.Candidates.Count', ENTRIES)
        self.assertEqual(ENTRIES.count('plan.Parts.Add(entry)'), 1)
        self.assertLess(ENTRIES.index('plan.Parts.Add(entry)'), ENTRIES.index('if (missing || duplicate)'))
        self.assertIn('!seen.Add(part)', ENTRIES)
        self.assertIn('entry.SourceId = -(i + 1)', ENTRIES)
        self.assertEqual(ENTRIES.count('plan.PartLookup.Add(part, entry)'), 1)

    def test_identity_is_independent_of_selection_and_row_order(self):
        self.assertIn('entry.SourceId = session.RegisterSource(part)', ENTRIES)
        self.assertIn('entry.Selected = session.SelectedParts.Contains(part)', ENTRIES)
        self.assertIn('if (entry.IsReferencePart) plan.ReferencePart = entry;', ENTRIES)
        self.assertIn('if (!sourceIds.ContainsKey(part))', SESSION)
        self.assertNotIn('sourceIds.Clear()', SESSION)

    def test_missing_destroyed_and_removed_are_distinct(self):
        self.assertIn('ReferenceEquals(part, null)', ENTRIES)
        self.assertIn('bool destroyed = part == null;', ENTRIES)
        self.assertIn('!vessel.Contains(part)', ENTRIES)
        for code in ('PLAN004', 'PLAN009', 'PLAN010', 'PLAN011'):
            self.assertIn(code, ENTRIES)
        self.assertLess(ENTRIES.index('entry.IsReferencePart ='), ENTRIES.index('if (destroyed ||'))
        self.assertLess(ENTRIES.rindex('continue;'), ENTRIES.index('plan.PartLookup.Add(part, entry)'))

    def test_unusable_rows_do_not_enter_processing(self):
        self.assertIn('ResolveSelection(session, plan.PartLookup.Keys)', BUILD)
        self.assertIn('Where(p => p.Action != WeldPartAction.Blocked).Select(p => p.Part)', FILES['WeldDiagnostics'])
        self.assertIn('plan.PartLookup.Values.Count(p => p.Selected)', (DATA / 'WeldPlanValidator.cs').read_text())
