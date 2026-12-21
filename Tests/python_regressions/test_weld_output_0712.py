"""Source contracts for the plan-to-output boundary. Runtime cases in WeldPlanWindows.md."""
import unittest
from weld_sources import WELDED_EXPORT, FILES, ROOT, method

BUILD = (ROOT / 'Welding/WeldPlanBuilder.cs').read_text()
SESSION = (ROOT / 'Welding/WeldSession.cs').read_text()
EXPORT = FILES['WeldExporter']
WRITE = method(WELDED_EXPORT, 'internal static string Export(WeldPlan plan)')
MODEL = method(FILES['StaticMuWriter.Welded'], 'internal void SaveWelded(WeldPlan plan,')
CONFIG = method(FILES['WeldConfigWriter'], 'internal static ConfigNode BuildWeldedConfig(WeldPlan plan)')


class WeldOutput(unittest.TestCase):
    def test_one_config_base_for_fuel_and_preview(self):
        generate = method(BUILD, 'static void GenerateConfiguration(')
        self.assertEqual(generate.count('BuildWeldedConfig(plan)'), 1)
        self.assertLess(generate.index('plan.FuelBasis ='), generate.index('plan.GeneratedConfigText ='))
        self.assertLess(generate.index('session.EditBaseline'), generate.index('plan.FinalConfigText ='))
        self.assertIn('if (!applyFuel) cfg = Copy(cfg)', FILES['WeldConfigWriter'])
        self.assertNotIn('BuildWeldedConfigText(', EXPORT)

    def test_decisions_drive_part_assembly(self):
        for token in ('m.ProducesModule', 'OrderBy(m => m.OriginalModuleIndex)', 'Copy(module.OutputConfig)',
                      'plan.EffectStanzas.nodes', 'plan.ResourceNodes', 'plan.InventoryConfig', 'plan.RetainedIVA',
                      'plan.CrewCapacity', 'plan.DryMass', 'plan.DryCost', 'source.Attachments.Where(n => n.Include)'):
            self.assertIn(token, CONFIG)
        for token in ('RetainWeldConfigModule(', 'CollectWeldResources(', 'ResolveWeldCrew(',
                      'CreateWeldInventory(', 'CopyWeldEffects(', 'WeldedPartExportWindow.session'):
            self.assertNotIn(token, CONFIG)

    def test_export_cannot_replan(self):
        for token in ('PrepareWeld(', 'WeldedTextWithFuel(', 'SelectedWeldParts(', 'BuildWeldTransformMap(',
                      'SampleWeldGroup(', 'ResolveWeldHatch(', 'ValidateEditedConfig('):
            self.assertNotIn(token, WRITE + MODEL)
        self.assertIn('var sources = plan.Sources;', MODEL)
        self.assertIn('plan.SelectedHatch', MODEL)
        self.assertIn('source.Morph?.SyncRingColliderStates()', MODEL)
        self.assertIn('plan.AnimationCurves', MODEL)
        self.assertIn('plan.AnimationCurves.Add(group, samples)', BUILD)

    def test_reviewed_plan_must_match(self):
        finish = method(EXPORT, 'static void FinishWeldExport()')
        for token in ('!fresh.CanExport', 'reviewed.FinalConfigText', 'reviewed.FuelTankConfigText',
                      'reviewed.SelectedHatch', 'reviewed.Sources.Select'):
            self.assertLess(finish.index(token), finish.index('WeldedPartExporter.Export(fresh)'))

    def test_commit_after_all_files(self):
        tokens = ('!plan.CanExport', 'plan.ExportDirectory != WeldExportDirectory', 'NameInUse(name, parent)',
                  'Directory.CreateDirectory(temporary)', 'writer.SaveWelded(plan,', 'plan.FinalConfigText, plan.PartTitle',
                  '"FuelTankTypes.cfg"), plan.FuelTankConfigText', 'Directory.Move(temporary, destination)', 'finally')
        positions = [WRITE.index(t) for t in tokens]
        self.assertEqual(positions, sorted(positions))
        self.assertIn('Directory.Delete(temporary, true)', WRITE)

    def test_rejected_fuel_candidate_restores_session(self):
        check = method(SESSION, 'internal void ValidateFuelCandidate(')
        self.assertIn('!candidate.CanExport || candidate.FuelBasis != basis', check)
        cleanup = check.split('finally')[1]
        for token in ('Plan = savedPlan', 'FuelSwitchConfig = savedBlocks', 'FuelBasis = savedBasis'):
            self.assertIn(token, cleanup)
