import unittest
from pathlib import Path
S=(Path(__file__).resolve().parents[2]/'PartSculptor/MorphedPartExporter.cs').read_text()
class ModuleIgnore(unittest.TestCase):
 def test_error_rows(self):
  self.assertIn('moduleErrors[type] = reason.Key',S)
  self.assertIn('hasError ? InvalidNameStyle(wrap) : wrap',S)
  self.assertIn('if (!hasError)',S)
 def test_right_checkbox(self):
  row=S.split('static void DrawWeldModuleRow(',1)[1].split('static void DrawWeld(int',1)[0]
  self.assertLess(row.index('"Ignore during weld"'),row.index('GUILayout.Toggle(ignored'))
  self.assertIn('weldIgnoredModules.Add(row.Name)',row)
 def test_final_filter(self):
  self.assertIn('ApplyUserIgnoredWeldModules(cfg, ignoredModules);',S)
  self.assertIn('fuelBlocks, out fuelTanks, ignoredModules)',S)
  self.assertIn('ValidateUserIgnoredWeldModules(configText, ignoredModules)',S)
 def test_dependencies(self):
  self.assertIn('Array.IndexOf(retained, before[index])',S)
  self.assertIn('if (next < 0)',S)
  self.assertIn('ValidateWeldFilteredBindings(configText, filteredBaseline)',S)
 def test_inventory_and_marker(self):
  self.assertIn('!IsUserIgnoredWeldModule("ModuleInventoryPart", ignoredModules)',S)
  self.assertIn('type == "Welded") return false;',S)
 def test_reset(self):
  self.assertIn('weldIgnoredModules.Clear();',S)
  self.assertIn('User-ignored module types:',S)
