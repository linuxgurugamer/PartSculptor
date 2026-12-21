"""Source integration contracts; in-game scenarios are in Tests/WeldHandlers.md."""
import unittest
from weld_sources import ROOT, FILES, method

REG = (ROOT / 'Welding/WeldHandlerRegistry.cs').read_text()
RULES = (ROOT / 'Welding/WeldRules.cs').read_text()
SETTINGS = (ROOT / 'Welding/WeldSettings.cs').read_text()
BUILDER = (ROOT / 'Welding/WeldPlanBuilder.cs').read_text()
REPORT = (ROOT / 'Welding/WeldPlanReport.cs').read_text()
WINDOW = FILES['WeldWindow']
VALIDATOR = FILES['WeldValidator']
DIAG = FILES['WeldDiagnostics']
CFG = (ROOT.parent / 'GameData/PartSculptor/WeldSettings.cfg').read_text()
RULE_CFG = (ROOT.parent / 'GameData/PartSculptor/Rules.cfg').read_text()
KEYS = ('warnModuleNotices', 'warnUnsupportedModules', 'warnUnmappedModules', 'warnFilteredModules',
        'warnOriginalConfig', 'warnCrewAndIVA', 'requireIntroAcknowledgment',
        'allowDebugIntroBypass', 'requireWarningAcknowledgment', 'confirmExcludedParts')


class HandlerOptionsAndWarningPolicy751(unittest.TestCase):
    def test_handler_owned_defaults_and_typed_validation(self):
        for handler, option, default in (
            ('Inventory', 'defaultMerge', 'r.Action == WeldModuleAction.Merge'),
            ('SolarPanel', 'allowFreeze', 'true'),
            ('RCS', 'allowEmptyAnimation', 'true'),
            ('RCSAnimation', 'allowEmptyAnimation', 'true'),
            ('Light', 'allowMissingAnimationFallback', 'true'),
        ):
            self.assertIn(f'result["{handler}"].BooleanOptions.Add("{option}", r => {default})', REG)
            self.assertIn(f'option.{option}', RULE_CFG)
        read = method(REG, 'static void ReadOptions(')
        for token in ('registration.BooleanOptions.ContainsKey(key)', 'rule.BooleanOptions.ContainsKey(key)',
                      'bool.TryParse(field.value, out value)', 'throw new FormatException',
                      'rule.BooleanOptions.Add(key, value)'):
            self.assertIn(token, read)
        parse = method(RULES, 'static WeldRule Parse(')
        self.assertLess(parse.index('WeldHandlerRegistry.Resolve(rule, handler)'), parse.index('WeldHandlerRegistry.ReadOptions(rule, node)'))
        get = method(REG, 'static bool BoolOption(')
        self.assertIn('rule.Handler != handler', get)
        self.assertIn('rule.BooleanOptions.TryGetValue(name, out value) ? value : defaultValue(rule)', get)

    def test_inventory_option_only_changes_initial_session_choice(self):
        self.assertIn('WeldHandlerRegistry.BoolOption(Find(InventoryModuleName), "Inventory", "defaultMerge")', RULES)
        self.assertIn('(defaultInventory == "Rule" && WeldRules.MergeInventory)', SETTINGS)
        self.assertIn('session.SumInventories = choice == 1;', WINDOW)
        self.assertIn('session.SumInventories, session.Exclusions', BUILDER)

    def test_solar_option_tightens_existing_checks(self):
        freeze = method(VALIDATOR, 'static bool CanFreezeWeldSolar(')
        for token in ('WeldRules.AllowSolarFreeze', 'panel.GetType() == typeof(ModuleDeployableSolarPanel)', 'HasWeldSolarAnimation(panel)'):
            self.assertIn(token, freeze)
        self.assertIn('!panel.isTracking || (freezeSolar && CanFreezeWeldSolar(panel))', VALIDATOR)
        self.assertIn('panel.deployState.ToString(), "EXTENDED"', VALIDATOR)
        self.assertIn('GUI.enabled = freezeEnabled && WeldRules.AllowSolarFreeze;', WINDOW)
        self.assertIn('CanFreezeWeldSolar(solarLive[i])', FILES['WeldModuleProcessor'])

    def test_animation_fallback_options_block_before_loss_of_function(self):
        rcs = BUILDER.split('if (samples.Count == 0 && Exporter.IsAnimatedWeldRcs(group.Module))', 1)[1].split('plan.AnimationCurves.Add', 1)[0]
        self.assertLess(rcs.index('!WeldRules.AllowEmptyRcsAnimation(controller.ModuleName)'), rcs.index('source.OwnedAnimationGroups.Remove(group)'))
        self.assertLess(rcs.index('controller.OutputConfig = null;'), rcs.index('WeldRules.WarnNotice(controller.ModuleName)'))
        self.assertIn('throw new InvalidOperationException', rcs)
        self.assertIn('Severity = WeldSeverity.Error, Code = "ANIM001"', BUILDER)
        light = FILES['WeldAnimationProcessor'].split('if (isLight && bindings.Count == 0)', 1)[1].split('if (bindings.Count == 0)', 1)[0]
        self.assertLess(light.index('!WeldRules.AllowMissingLightAnimationFallback'), light.index('definition.RemoveValue("animationName")'))
        self.assertIn('throw new InvalidOperationException', light)
        self.assertIn('definition.AddValue("useAutoDim", autoDim.ToString())', light)

    def test_settings_load_report_and_default_confirmation_policies(self):
        for key in KEYS:
            prop = key[0].upper() + key[1:]
            self.assertIn(key + ' = true', CFG)
            self.assertIn(f'{key} = ReadBool(node, "{key}", {key});', SETTINGS)
            self.assertIn(f'{key} = " + WeldSettings.{prop}', REPORT)
        self.assertIn('WeldHandlerRegistry.EffectiveOptions(rule)', REPORT)

    def test_warning_visibility_does_not_replace_validation_or_raw_risk_features(self):
        self.assertIn('WarnNotice(string name) => WeldSettings.WarnModuleNotices && WarnModule(name)', RULES)
        self.assertIn('WarnNotice(name) && !HasExplicitSupport(name)', RULES)
        self.assertIn('WeldSettings.WarnFilteredModules && FilterSource(name) && Warn(name)', RULES)
        self.assertIn('!PartSculptorWhiteBlacklist.LegacyIgnoredModule(name) && !IsGlowStrip(name)', RULES)
        self.assertIn('return !WeldRules.WarnModule(type);', DIAG)
        self.assertIn('AddWeldWarningReason(reasons, reason, type);', DIAG)
        self.assertIn('WeldSettings.WarnUnmappedModules && WeldRules.WarnNotice(type)', DIAG)
        self.assertIn('features = WeldSettings.VisibleWarningFeatures(features);', DIAG)
        self.assertIn('WeldSettings.VisibleWarningFeatures(feature.Key)', WINDOW)
        self.assertIn('if (useOriginalConfig && WeldSettings.WarnOriginalConfig)', DIAG)
        self.assertIn('if (session.UseOriginalConfig && WeldSettings.WarnOriginalConfig)', WINDOW)
        self.assertIn('if (liveFeatures != weldFeatures || !liveUnmappedModules.SetEquals(weldUnmappedModules))', VALIDATOR)
        self.assertIn('if (controlSurfaceError != null) throw new InvalidOperationException(controlSurfaceError);', VALIDATOR)

    def test_acknowledgment_paths_share_policy_and_still_revalidate(self):
        self.assertIn('WeldSettings.HasIntroAcknowledgment(weldIntroAcknowledged)', WINDOW)
        self.assertIn('if (!RequireIntroAcknowledgment || sessionAcknowledged) return true;', SETTINGS)
        self.assertIn('AllowDebugIntroBypass && File.Exists', SETTINGS)
        self.assertIn('return RequireWarningAcknowledgment && (useOriginalConfig || features != WeldFeatures.None', SETTINGS)
        self.assertIn('WeldSettings.NeedsWarningAcknowledgment(session.UseOriginalConfig, weldFeatures,', WINDOW)
        self.assertIn('WeldSettings.NeedsWarningAcknowledgment(session.UseOriginalConfig, liveFeatures, liveModuleWarnings, liveExperimentalWarnings)', VALIDATOR)
        self.assertIn('ConfirmExcludedParts && omittedCount > 0', SETTINGS)
        self.assertLess(WINDOW.index('weldOmissions = CollectWeldOmissions();'), WINDOW.index('!WeldSettings.NeedsExcludedPartConfirmation(weldOmissions.Count)'))
        confirmation = method(WINDOW, 'static void DrawWeldConfirmation(')
        for token in ('ValidateWeldWarning();', 'var current = CollectWeldOmissions();', 'weldConfirmationRevision != session.Revision', 'FinishWeldExport();'):
            self.assertIn(token, confirmation)
        self.assertIn('session.GetPlan(forceRefresh: true)', FILES['WeldExporter'])


if __name__ == '__main__':
    unittest.main()
