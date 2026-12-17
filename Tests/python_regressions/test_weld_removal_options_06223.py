"""Source-level contracts for selective weld removal; runtime needs KSP."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text(encoding='utf-8-sig')
def section(a, b):
    return S.split(a, 1)[1].split(b, 1)[0]
class WeldRemovalOptions(unittest.TestCase):
    def test_ui_modes_and_invalidation(self):
        self.assertIn('"Remove functional modules, leave IVA and crew"', S)
        self.assertEqual(S.count('GUILayout.Toggle(includeWeldSeparators, "Include engine plates, decouplers, seperators, wheels and landing gear without functionality")'), 1)
        self.assertNotIn('"Remove all wheel modules"', S)
        self.assertIn('keepWeldIVAAndCrew = false;', S)
        self.assertIn('includeWeldSeparators = false;', S)
        self.assertNotIn('removeWeldWheelModules', S)
        self.assertNotIn('wheelGuiEnabled', S)
        self.assertIn('removeWeldFunctionality = chosen != 0;\n                    keepWeldIVAAndCrew = chosen == 1;', S)
        changed = section('static void WeldRemovalOptionsChanged()', 'static void RefreshWeldModuleWarnings()')
        for token in ('++weldRevision;', 'ClearPreview();', 'confirmWeldWarning = false;', 'RefreshWeldModuleWarnings();'):
            self.assertIn(token, changed)
    def test_crew_and_iva_independent_of_module_retention(self):
        build = section('static ConfigNode BuildWeldedConfig(', '// Comments are emitted as text')
        self.assertIn('if (!removeFunctionality && !HasWeldSeparator(p))', build)
        self.assertIn('if ((!removeFunctionality || source.KeepIVAAndCrew) && !HasWeldSeparator(p))', build)
        self.assertLess(build.index('cfg.AddNode(CopyWeldEngineModule(source, module));'), build.index('crewCapacity += p.CrewCapacity;'))
        self.assertIn('if (retainedIVA != null) cfg.AddNode(retainedIVA);', build)
        self.assertIn('if (!removeFunctionality) CopyWeldEffects(cfg, sources);', build)
        self.assertEqual(S.count('StaticMuWriter.ResolveWeldHatch(anchor, parts, removeFunctionality && !keepIVAAndCrew, selectedHatch)'), 2)
        self.assertIn('new StaticMuWriter(anchor, gameData, temporary, true, removeFunctionality && !keepIVAAndCrew, null)', S)
        self.assertIn('messages.Add(removeFunctionality && !keepIVAAndCrew ? "Crew capacity will be removed."', S)
    def test_wheel_omission_preserves_source_slots_and_modifiers(self):
        prep = section('static List<WeldSource> PrepareWeld(', 'static Vector3 WeldPoint(')
        self.assertLess(prep.index('source.OriginalModuleSlots ='), prep.index('source.RemovedWheelModules.Add(module)'))
        self.assertIn('if (IsWeldWheelDefinition(p, module)) source.RemovedWheelModules.Add(module);', prep)
        self.assertIn('omitted.UnionWith(source.RemovedWheelModules);', prep)
        self.assertIn('return !source.RemovedWheelModules.Contains(module)', S)
        self.assertIn('ModulePartSculptor.IsWheelModuleName(module.moduleName)', S)
        self.assertIn('ModulePartSculptor.IsWheelModuleName(type.Name)', S)
    def test_wheel_warning_and_export_guard(self):
        self.assertIn('Wheel modules removed: wheels and landing legs will be static', S)
        self.assertIn('AddWeldWarningReason(experimentalReasons, "Wheel modules removed:', S)
        self.assertIn('ValidateWeldWheelDefinitions(configText, parts);', S)
        self.assertIn('ValidateWeldWheelDefinitions(previewText, SelectedWeldParts());', S)
        self.assertIn('if (!removeFunctionality && !removeWheelModules && result.Any', S)
        self.assertIn('Removed by wheel-module removal option.', S)
if __name__ == '__main__': unittest.main()
