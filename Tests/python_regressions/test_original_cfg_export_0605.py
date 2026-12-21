"""Original-config export source contracts; live ConfigNode and KSP checks are manual."""
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE, FILES, method
SRC = EXPORT_SOURCE
UTIL = FILES['PartExportUtilities']
PARSER = method(UTIL, 'internal static ConfigNode ParseOriginalFile(') + method(UTIL, 'internal static ConfigNode FindOriginalPart(')
from weld_sources import FILES
WINDOW = FILES['MorphedPartExportWindow']
LOAD = FILES['PartConfigLoader']
PLAN = SRC.split('internal static ExportPlan CreatePlan(', 1)[1].split('static void AddChoice(', 1)[0]
BUILD = SRC.split('static ConfigNode BuildConfig(', 1)[1].split('static void AddNode(', 1)[0]
VALIDATE = SRC.split('internal void Validate(Part part, Transform model)', 1)[1].split('internal static ExportPlan CreatePlan(', 1)[0]

class OriginalConfigExport0605(unittest.TestCase):
    def test_default_stays_loaded_and_checkbox_is_in_scroll_body(self):
        self.assertIn('GetExportPlan(bool useOriginalConfig = false)', SRC)
        self.assertIn('owner.GetExportPlan()', WINDOW)
        body = WINDOW.split('static void Draw(int id)',1)[1].split('GUILayout.BeginScrollView(',1)[1].split('GUILayout.EndScrollView();',1)[0]
        self.assertIn('GUILayout.Toggle(plan.UseOriginalConfig, "Use original part cfg as the basis")', body)
        self.assertIn('OriginalPartConfig originalConfig = PartConfigLoader.LoadOriginal(part);', PLAN)
        self.assertIn('plan.Source = originalConfig.Config;', PLAN)
        self.assertIn('else plan.Source = part.partInfo.partConfig;', PLAN)

    def test_missing_or_ambiguous_raw_part_cannot_be_exported_as_original(self):
        for text in ('part.GetPartFilePath()', 'Path.GetFullPath(part.GetPartFilePath())', 'if (!File.Exists(path)) throw',
                     'ConfigNode.Parse(snapshot)', 'root.GetNodes("PART")', 'root.name == "PART"',
                     'NormalizePartName(candidateName), NormalizePartName(info.name)',
                     'if (result != null)', 'if (result == null)', 'No matching literal PART block'):
            self.assertIn(text, LOAD + PARSER)
        self.assertNotIn('partConfig', LOAD + PARSER)
        self.assertIn(".Replace('_', '.')", UTIL)

    def test_selected_config_drives_module_and_section_review_and_output(self):
        for block in (PLAN, BUILD):
            self.assertIn('ConfigNode source = plan.Source;', block)
            self.assertNotIn('ConfigNode source = part.partInfo.partConfig;', block)
        self.assertIn('source.GetNodes("MODULE")', PLAN)
        self.assertIn('source.nodes', PLAN)
        self.assertIn('if (!useOriginalConfig)', PLAN)
        self.assertIn('AddChoice(plan, ordinals, type, original, null, null);', PLAN)
        self.assertIn('source.GetNodes("RESOURCE")', BUILD)
        self.assertIn('source.GetNodes("INTERNAL")', BUILD)
        self.assertIn('Copy(choice.Config)', BUILD)

    def test_switch_rebuilds_plan_and_failed_switch_retains_previous_plan(self):
        change = WINDOW.split('static void ApplyRequestedConfigSource()',1)[1].split('static void Draw(int id)',1)[0]
        self.assertIn('Event.current.type != EventType.Layout', change)
        self.assertIn('requestedOriginalConfig = originalConfig;', WINDOW)
        self.assertIn('ApplyRequestedConfigSource();', WINDOW)
        self.assertLess(change.index('owner.GetExportPlan(originalConfig)'), change.index('plan = replacement;'))
        self.assertIn('review = plan.HasIssues;', change)
        self.assertIn('Previous source retained.', change)
        self.assertIn('Changing source resets module removal choices.', WINDOW)

    def test_revalidation_reads_same_basis_and_does_not_compare_raw_node_identity(self):
        self.assertIn('CreatePlan(part, model, UseOriginalConfig)', VALIDATE)
        self.assertIn('fresh.OriginalFileText, OriginalFileText', VALIDATE)
        self.assertIn('fresh.OriginalConfigPath, OriginalConfigPath', VALIDATE)
        self.assertIn('!UseOriginalConfig && fresh.Modules[i].Config != Modules[i].Config', VALIDATE)
        self.assertIn('fresh.Modules[i].Live != Modules[i].Live', VALIDATE)
        self.assertIn('plan.OriginalFileText = originalConfig.FileText;', PLAN)
        self.assertIn('File.ReadAllText(path)', LOAD)

    def test_both_bases_keep_baked_model_without_opt_out(self):
        for text in ('cfg.AddNode("MODEL").AddValue("model", ExportDirectory + "/" + name + "/model")',
                     'cfg.AddValue("rescaleFactor", "1")', 'cfg.AddValue("mass", Number(mass))',
                     'AddNode(cfg, source, "node_stack_" + node.id, node)', 'Number(r.maxAmount)',
                     'if (choice.Remove) continue;', 'CopyLiveNumbers(choice.Config, copy, choice.Live)'):
            self.assertIn(text, BUILD)
        self.assertNotIn('AddValue("name", "ExcludePartSculptor")', BUILD)
        self.assertNotIn('AddValue("PartSculptorBakedExport"', BUILD)
        self.assertIn('Patches may still apply to the new part on restart.', WINDOW)
