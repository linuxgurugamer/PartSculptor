"""Portable fuel outputs and multi-select UI contracts (KSP testing remains required)."""
import itertools
import unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
FUEL=(ROOT/'PartSculptor/GeneratedFuelConfig.cs').read_text()
GEN=(ROOT/'PartSculptor/ProceduralPartGenerator.cs').read_text()
MODS=('B9PartSwitch','Firespitter','InterstellarFuelSwitch')

class GeneratedFuelConfig0625(unittest.TestCase):
    def test_picker_selection_and_commit(self):
        for token in ('"Select desired resources, then click OK"', 'selected.Add(resource.Name)',
                      'GUILayout.BeginScrollView(pickerScroll)', 'GUILayout.Toggle(before, r.Name)',
                      'proposed.Resources.AddRange(setup.Resources.Where(r => selected.Contains(r.Name)))',
                      '!proposed.Resources.Exists(old => old.Name == r.Name)', 'Queue(CommitPicker)',
                      'Queue(CancelPicker)', '"Add resources" : "Change resources"',
                      'EditCapacity(geometry, setup, row)', 'row.Fill = GUILayout.TextField'):
            self.assertIn(token,FUEL)
        self.assertIn('fuelConfig.ApplyPendingChanges()',GEN)
        self.assertIn('fuelConfig.DrawPicker(window,wrap)',GEN)
        self.assertNotIn('GUILayout.Button("Add "+r.Name)',FUEL)
    def test_all_switchers_and_no_install_gate(self):
        self.assertIn('if (Requested(mode)) requested.Add(mode)',FUEL)
        self.assertIn('"MODULE" + Needs + condition + "]"',FUEL)
        self.assertIn('foreach (string earlier in preceding) condition += "," + ExcludeSwitcher(earlier)',FUEL)
        self.assertIn('preceding.Add(Conditions[(int)mode])',FUEL)
        validate=FUEL.split('void Validate(GeneratedPrimitive geometry)',1)[1].split('internal void Append(',1)[0]
        self.assertNotIn('Installed(',validate)
        self.assertNotIn('Available(',validate)
        self.assertIn('HasSwitcher ? Setups.Count : 1',validate)
    def test_exclusive_condition_truth_table_reference(self):
        for bits in itertools.product((False,True),repeat=3):
            installed=dict(zip(MODS,bits))
            for requested in (tuple(m for m, use in zip(MODS, choices) if use) for choices in itertools.product((False, True), repeat=3)):
                conditions=[(m, *('!'+x for x in requested[:i])) for i,m in enumerate(requested)]
                def matches(terms):
                    return all(not installed[t[1:]] if t.startswith('!') else installed[t] for t in terms)
                active=[m for m,c in zip(requested,conditions) if matches(c)]
                self.assertEqual(active,[m for m in requested if installed[m]][:1])
                for stock_enabled in (False, True):
                    stock = stock_enabled and matches(tuple('!' + m for m in requested))
                    self.assertEqual(stock, stock_enabled and not active)
    def test_stock_first_and_live_compile(self):
        self.assertIn('foreach (Resource r in Setups[0].Resources)',FUEL)
        self.assertIn('"RESOURCE" + Needs + string.Join(",", preceding.Select(ExcludeSwitcher).ToArray())',FUEL)
        self.assertIn('subtype.AddValue("addedCost", Number(-stockFuelCost))',FUEL)
        self.assertIn('GeneratedFuelConfig.ResolveForLiveCompile(source.config)',GEN)
        self.assertIn('if (installed != negated)',FUEL)
        self.assertIn('node.name = BaseName(node.name)',FUEL)
        self.assertIn('string kind = BaseName(node.name)',FUEL)
