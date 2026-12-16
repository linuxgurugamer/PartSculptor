"""Source integration contracts for individual module-instance selection.

Full model/controller behavior requires testing inside the KSP editor.
"""
import unittest
from pathlib import Path

S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
UI = S.split('static void DrawWeldModules(', 1)[1].split('static void DrawWeldModuleRow(', 1)[0]
ROW = UI.split('static void DrawWeldPartModules(', 1)[1]
KEYS = S.split('internal sealed class WeldInstanceIgnores', 1)[1].split('internal sealed class WeldModuleInstanceRow', 1)[0]
AUDIT = S.split('internal static WeldModuleAudit GetWeldModuleAudit(', 1)[1].split('internal static string FinalWeldModuleAuditText(', 1)[0]
SLOTS = S.split('static IEnumerable<KeyValuePair<string, T>> WeldInstanceSlots<T>(', 1)[1].split('static List<WeldSource> PrepareWeld(', 1)[0]
PREP = S.split('static List<WeldSource> PrepareWeld(', 1)[1].split('static Vector3 WeldPoint(', 1)[0]
WELD = S.split('internal static string BuildWeldedConfigText(', 1)[1].split('internal sealed class StaticMuWriter', 1)[0]

class WeldModuleInstances(unittest.TestCase):
    def test_toggle_and_independent_rows(self):
        self.assertIn('Advanced mode (show modules for each selected part)', UI)
        self.assertIn('weldShowPartModules = weldShowPartModulesInput;', UI)
        self.assertIn('DrawWeldPartModules(wrap);', UI)
        self.assertIn('foreach (var partRow in weldModules.Parts)', ROW)
        self.assertIn('foreach (var instance in visible)', ROW)
        self.assertIn('instance.Name + " #" + (instance.Ordinal + 1)', ROW)
        self.assertIn('weldIgnoredInstances.Set(partRow.Part, instance.Name, instance.Ordinal, chosen)', ROW)
        self.assertIn('if (!hasError || ignored)', ROW)
        self.assertLess(ROW.index('"Ignore during weld"'), ROW.index('GUILayout.Toggle(ignored || ignoredType'))
        self.assertIn('partRow.Label.IndexOf(weldModuleFilter, StringComparison.OrdinalIgnoreCase)', ROW)

    def test_indented_module_sections(self):
        self.assertIn('alignment = TextAnchor.MiddleLeft', ROW)
        self.assertIn('partHeading, GUILayout.ExpandWidth(true)', ROW)
        self.assertLess(ROW.index('partHeading, GUILayout.ExpandWidth(true)'), ROW.index('GUILayout.Space(48f);'))
        self.assertLess(ROW.index('GUILayout.Space(48f);'), ROW.index('foreach (var instance in visible)'))
        self.assertIn('GUILayout.BeginVertical(GUILayout.ExpandWidth(true));', ROW)

    def test_part_visibility_controls(self):
        self.assertIn('GUILayout.Button("Show modules for all parts")', ROW)
        self.assertIn('GUILayout.Button("Hide modules for all parts")', ROW)
        self.assertIn('requestedCollapsedModuleParts.UnionWith(weldModules.Parts.Select(p => p.Part))', ROW)
        self.assertIn('bool expanded = !weldCollapsedModuleParts.Contains(partRow.Part)', ROW)
        self.assertLess(ROW.index('GUILayout.Toggle(expanded'), ROW.index('GUILayout.Label(partRow.Label'))
        self.assertLess(ROW.index('if (!expanded) continue;'), ROW.index('foreach (var instance in visible)'))
        self.assertIn('if (!firstVisiblePart) GUILayout.Space(16f);', ROW)
        self.assertIn('requestedCollapsedModuleParts.Remove(partRow.Part)', ROW)
        self.assertIn('requestedCollapsedModuleParts.Add(partRow.Part)', ROW)
        self.assertIn('weldCollapsedModuleParts.UnionWith(requestedCollapsedModuleParts)', UI)
        self.assertIn('weldCollapsedModuleParts.Clear();', S)
        self.assertIn('requestedCollapsedModuleParts.Clear();', S)
        visibility = ROW.split('foreach (var instance in visible)', 1)[0]
        self.assertNotIn('WeldModuleIgnoreChanged()', visibility)
        self.assertNotIn('weldIgnoredInstances.Set', visibility)

    def test_spacing_around_visibility_buttons(self):
        buttons = ROW.split('int shown = 0;', 1)[0]
        before, _, after = buttons.partition('GUILayout.Button("Show modules for all parts")')
        self.assertIn('GUILayout.Space(16f);', before)
        self.assertIn('GUILayout.Button("Hide modules for all parts")', after)
        self.assertTrue(after.rstrip().endswith('GUILayout.Space(16f);'))

    def test_part_reference_and_name_ordinal_identity(self):
        self.assertIn('Dictionary<Part, HashSet<string>> byPart', KEYS)
        self.assertIn('Key(name, occurrence)', KEYS)
        self.assertIn('if (value) keys.Add(Key(name, occurrence));', KEYS)
        self.assertIn('keys.Remove(Key(name, occurrence))', KEYS)
        self.assertIn('counts[name] = occurrence + 1;', SLOTS)
        self.assertIn('WeldInstanceIgnores.Key(name, occurrence)', SLOTS)
        self.assertIn('weldIgnoredInstances.Clear();', S)

    def test_all_instances_from_config_patched_and_live(self):
        self.assertIn('report.Parts.Add(partRow);', AUDIT)
        self.assertIn('for (int i = 0; i < total; ++i)', AUDIT)
        self.assertIn('Ordinal = i, Configured = i < chosen', AUDIT)
        self.assertIn('states.TryGetValue(WeldInstanceIgnores.Key(name, i)', AUDIT)
        self.assertIn('partRow.Errors.TryGetValue(instance.Name, out error)', ROW)

    def test_filter_before_merge_and_binding_planning(self):
        self.assertIn('source.Config = Copy(source.Config);', SLOTS)
        self.assertIn('source.InstanceIgnores.ForPart(source.Part)', SLOTS)
        self.assertIn('source.Config.RemoveNode(pair.Value);', SLOTS)
        self.assertIn('pair.Value.GetValue("name") != "Welded"', SLOTS)
        for planner in ['PlanWeldEngineTransforms', 'PlanWeldSolarPanels', 'PlanDuplicateEngineModules', 'PlanGeneralWeldModules', 'PlanWeldB9Modules']:
            self.assertLess(PREP.index('ApplySourceInstanceIgnores(source, removeFunctionality);'), PREP.index(planner + '('))
        self.assertIn('WeldInstanceLiveModules(p, ignoredInstances)', S)
        self.assertIn('WeldInstanceLiveModules(source.Part, source.InstanceIgnores).OfType<ModuleControlSurface>()', S)

    def test_preserve_correct_local_reference(self):
        self.assertIn('WeldInstanceSlots(source.OriginalModuleSlots', SLOTS)
        self.assertIn('entry.Key == original[index].Key', SLOTS)
        self.assertIn('if (next < 0)', SLOTS)
        self.assertIn('node.SetValue(field, next.ToString(CultureInfo.InvariantCulture), true);', SLOTS)
        self.assertIn('source.OriginalModuleSlots = retained.Select(pair => pair.Value).ToArray();', SLOTS)
        self.assertIn('source.RemovedWheelModules.Clear();', SLOTS)

    def test_inventory_preview_and_export(self):
        self.assertIn('SelectMany(p => WeldInstanceLiveModules(p, ignoredInstances))', S)
        self.assertIn('CreateWeldInventory(sources.Select(source => source.Part), sumInventories, sources[0].InstanceIgnores)', S)
        self.assertIn('RestoreWeldInventory(previewText, SelectedWeldParts(), sumWeldInventories, weldIgnoredInstances)', S)
        self.assertIn('PrepareWeld(anchor, parts, false, removeFunctionality, useOriginalConfig, freezeSolar, keepIVAAndCrew, removeWheelModules, ignoredInstances)', WELD)
        self.assertIn('PrepareWeld(anchor, parts, true, removeFunctionality, useOriginalConfig, freezeSolar, keepIVAAndCrew, removeWheelModules, ignoredInstances)', WELD)
        self.assertIn('ValidateInstanceIgnoredWeldModules(configText, filteredBaseline, parts, ignoredInstances)', WELD)
        self.assertIn('User-ignored source #', S)

if __name__ == '__main__':
    unittest.main()
