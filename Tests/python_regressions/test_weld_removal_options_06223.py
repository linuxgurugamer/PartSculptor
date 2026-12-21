"""Source-level contracts for selective weld removal; runtime needs KSP."""
import unittest
from pathlib import Path
from weld_sources import WELDED_EXPORT, EXPORT_SOURCE
S = EXPORT_SOURCE
def section(a, b):
    return S.split(a, 1)[1].split(b, 1)[0]
class WeldRemovalOptions(unittest.TestCase):
    def test_ui_modes_and_invalidation(self):
        self.assertIn('"Remove functional modules, leave IVA and crew"', S)
        self.assertEqual(S.count('GUILayout.Toggle(session.IncludeSeparators == true, "Include engine plates, decouplers, separators, wheels and landing gear without functionality")'), 1)
        self.assertNotIn('"Remove all wheel modules"', S)
        self.assertIn('session.KeepIVAAndCrew = session.FreezeSolarPanels = false;', S)
        from weld_sources import ROOT
        self.assertIn('bool? IncludeSeparators;', (ROOT / 'Welding/WeldSession.cs').read_text())
        self.assertNotIn('removeWeldWheelModules', S)
        self.assertNotIn('wheelGuiEnabled', S)
        self.assertIn('session.RemoveFunctionality = chosen != 0;\n                    session.KeepIVAAndCrew = chosen == 1;', S)
        changed = section('static void WeldRemovalOptionsChanged()', 'static void RefreshWeldModuleWarnings()')
        for token in ('session.Invalidate();', 'ClearPreview();', 'confirmWeldWarning = false;', 'RefreshWeldModuleWarnings();'):
            self.assertIn(token, changed)
    def test_crew_and_iva_independent_of_module_retention(self):
        build = section('static ConfigNode BuildWeldedConfig(', '// Comments are emitted as text')
        self.assertIn('plan.PartLookup[p].Modules.Where(m => m.ProducesModule', build)
        crew = section('internal static void ResolveWeldCrew(', 'static ConfigNode BuildWeldedConfig(')
        self.assertIn('bool keepCrew = (!removeFunctionality || source.KeepIVAAndCrew) && !HasWeldVisualOnlyPart(p)', crew)
        self.assertLess(crew.index('if (keepCrew)'), crew.index('crewCapacity += p.CrewCapacity;'))
        self.assertIn('if (keepCrew && !session.OmitInterior', crew)
        self.assertLess(build.index('cfg.AddNode(Copy(module.OutputConfig));'), build.index('plan.CrewCapacity.ToString'))
        self.assertIn('if (plan.RetainedIVA != null) cfg.AddNode(Copy(plan.RetainedIVA));', build)
        self.assertIn('foreach (ConfigNode stanza in plan.EffectStanzas.nodes) cfg.AddNode(Copy(stanza));', build)
        self.assertIn('var retainedHatch = plan.SelectedHatch;', S)
        self.assertIn('new StaticMuWriter(plan.ReferencePart.Part, gameData, temporary, true, plan.StripCrew, null)', WELDED_EXPORT)
        self.assertIn('messages.Add(removeFunctionality && !keepIVAAndCrew ? "Crew capacity will be removed."', S)
    def test_wheel_omission_preserves_source_slots_and_modifiers(self):
        prep = section('static List<WeldSource> PrepareWeld(', 'static Vector3 WeldPoint(')
        self.assertLess(prep.index('source.OriginalModuleSlots ='), prep.index('source.RemovedWheelModules.Add(module)'))
        self.assertIn('if (IsWeldWheelDefinition(p, module)) source.RemovedWheelModules.Add(module);', prep)
        self.assertIn('omitted.UnionWith(source.RemovedWheelModules);', prep)
        self.assertIn('return !source.RemovedWheelModules.Contains(module)', S)
        self.assertIn('WeldRules.IsWheel(type)', S)
        self.assertIn('WeldRules.Controller(module) == "Wheel"', S)
    def test_wheel_warning_and_export_guard(self):
        self.assertIn('Wheel modules removed: wheels and landing legs will be static', S)
        self.assertIn('AddWeldWarningReason(experimentalReasons, "Wheel modules removed:', S)
        self.assertIn('ValidateWeldWheelDefinitions(configText, parts);', S)
        self.assertIn('ValidateWeldWheelDefinitions(previewText, SelectedWeldParts());', S)
        self.assertIn('if (!removeFunctionality && !removeWheelModules && result.Any', S)
        self.assertIn('Removed by wheel-module removal option.', S)
if __name__ == '__main__': unittest.main()
