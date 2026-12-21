import unittest
from pathlib import Path
from weld_sources import EXPORT_SOURCE, ROOT
S=EXPORT_SOURCE
class ModuleIgnore(unittest.TestCase):
 def test_error_rows(self):
  self.assertNotIn('moduleErrors[type] = reason.Key',S)
  self.assertIn('hasError ? InvalidNameStyle(wrap) : ModuleStatusStyle(',S)
  self.assertIn('bool editable = enabled && !required && !ignoredType;',S)
 def test_right_checkbox(self):
  row=S.split('static void DrawWeldModuleRow(',1)[1].split('static void DrawWeld(int',1)[0]
  self.assertLess(row.index('"Ignore during weld"'),row.index('GUILayout.Toggle(selected'))
  self.assertIn('session.IgnoredModules.Add(row.Name)',row)
 def test_both_views_keep_controls_visible(self):
  self.assertIn('DrawModuleIgnoreControl(row.Name, ignored, false, hasError)', S)
  self.assertIn('DrawModuleIgnoreControl(instance.Name, ignored, ignoredType, hasError)', S)
  self.assertIn('new GUILayout.VerticalScope(GUILayout.Width(width))', S)
  self.assertIn('GUILayout.Toggle(selected, selected ? "Yes" : "No", GUI.skin.button', S)
  self.assertIn('return editable ? chosen : ignored;', S)
  self.assertIn('finally { GUI.enabled = enabled; }', S)
 def test_final_filter(self):
  self.assertIn('ApplyUserIgnoredWeldModules(cfg, ignoredModules);',S)
  self.assertIn('var ignoredModules = plan.IgnoredModules;',S)
  self.assertIn('ValidateUserIgnoredWeldModules(configText, ignoredModules)',S)
 def test_dependencies(self):
  self.assertIn('Array.IndexOf(retained, before[index])',S)
  self.assertIn('if (next < 0)',S)
  self.assertIn('ValidateWeldFilteredBindings(configText, filteredBaseline)',S)
 def test_inventory_and_marker(self):
  self.assertIn('!WeldInstanceIgnores.IsTypeIgnored(inventory.moduleName, ignoredModules)',S)
  self.assertIn('type == "Welded") return false;',(ROOT/'Welding/WeldInstanceIgnores.cs').read_text())
 def test_reset(self):
  self.assertIn('session.IgnoredModules.Clear();',S)
  self.assertIn('User-ignored module types:',S)
