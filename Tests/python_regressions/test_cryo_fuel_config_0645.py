import itertools
import unittest
from pathlib import Path

SOURCE = (Path(__file__).resolve().parents[2] / 'PartSculptor/GeneratedFuelConfig.cs').read_text()

class CryoFuelConfig0645(unittest.TestCase):
    def test_source_contract(self):
        for token in ('condition += ",!CryoTanks"', '"!B9PartSwitch|CryoTanks"', 'preceding.Select(ExcludeSwitcher)', "clause.Split('|')", 'id == "CryoTanks" ? CryoTanksInstalled()', 'if (!matched)'):
            self.assertIn(token, SOURCE)

    def test_fallback_truth_table(self):
        mods = ('B9PartSwitch', 'Firespitter', 'InterstellarFuelSwitch')
        for bits in itertools.product((False, True), repeat=4):
            installed = dict(zip(mods + ('CryoTanks',), bits))
            def matches(clauses):
                return all(any(not installed[t[1:]] if t.startswith('!') else installed[t] for t in c.split('|')) for c in clauses)
            for flags in itertools.product((False, True), repeat=3):
                requested = [m for m, flag in zip(mods, flags) if flag]
                preceding, active = [], []
                for m in requested:
                    clauses = [m] + (['!CryoTanks'] if m == mods[0] else []) + preceding
                    if matches(clauses): active.append(m)
                    preceding.append('!B9PartSwitch|CryoTanks' if m == mods[0] else '!'+m)
                expected = [m for m in requested if installed[m] and (m != mods[0] or not installed['CryoTanks'])][:1]
                self.assertEqual(active, expected)
                self.assertEqual(matches(preceding), not expected)
