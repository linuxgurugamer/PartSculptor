"""Source integration checks for attachment resolution, totals and validation."""
import unittest
from weld_sources import ROOT, FILES, method

BUILD = (ROOT / 'Welding/WeldPlanBuilder.cs').read_text()
VALIDATE = (ROOT / 'Welding/WeldPlanValidator.cs').read_text()
MAP = FILES['WeldTransformMapper']
CFG = FILES['WeldConfigWriter']
RES = FILES['WeldResourceProcessor']
EXPORT = FILES['WeldExporter']


class WeldStages079(unittest.TestCase):
    def test_no_second_node_allocator(self):
        self.assertEqual(MAP.count('WeldStackNodeId('), 2)
        self.assertNotIn('WeldStackNodeId(', CFG + BUILD)
        self.assertIn('source.Attachments.Where(n => n.Include)', CFG)
        self.assertIn('foreach (var node in source.Attachments)', BUILD)
        self.assertIn('if (group.Count() > 1)', MAP)
        self.assertIn('entry.DuplicateId = true', MAP)
        self.assertIn('!source.AttachmentNodeNames.ContainsKey(node.id)', MAP)

    def test_snapshot_records_consumed_nodes_and_scaled_pose(self):
        node = method(MAP, 'static WeldAttachmentPlan SnapshotNode(')
        for field in ('Size = node.size', 'WeldPoint(source, node.position)', 'source.Rotation * node.orientation',
                      'InternalConnection = connected', 'Include = !connected && !source.CompoundVisualOnly',
                      'source.Attachments.Add(entry)'):
            self.assertIn(field, node)
        writer = method(MAP, 'static void AddWeldedNode(')
        self.assertIn('Vector(node.Position)', writer)
        self.assertIn('node.Size.ToString', writer)
        self.assertIn('int i = 7', writer)

    def test_external_surface_precedes_anchor_fallback(self):
        stage = method(MAP, 'static void PlanWeldAttachmentNodes(')
        self.assertIn('if (!candidate.Include) continue;', stage)
        self.assertIn('candidate.Include = false;', stage)
        self.assertIn('if (surface == null || candidate.ExternallyAttached) surface = candidate;', stage)
        self.assertEqual(stage.count('surface.Include = true;'), 1)
        self.assertIn('MultipleWeldSurfaces(plan.Sources)', BUILD)
        self.assertIn('MultipleWeldSurfaces(sources)', CFG)
        self.assertIn('plan.Attachments.Count(n => n.Include)', BUILD)

    def test_cost_and_mass_include_visual_sources(self):
        totals = method(BUILD, 'static void CalculateTotals(')
        for expression in ('plan.Sources.Sum(s => s.Mass)', 'plan.Sources.Sum(s => s.DryCost)',
                           'plan.DryMass + plan.ResourceMass', 'plan.DryCost + plan.ResourceCost'):
            self.assertIn(expression, totals)
        self.assertNotIn('IncludeFunctionality', totals)
        self.assertIn('resource.Amount * definition.density', RES)
        self.assertIn('resource.Amount * definition.unitCost', RES)
        self.assertLess(RES.index('AddInitialWeldFuel(cfg, setups, loadout)'), RES.index('dryCost.Value + cost'))
        self.assertIn('plan.AttachmentCount = WeldPlanValidator.ValidateAttachments(final)', BUILD)

    def test_structure_and_pending_decisions(self):
        for field in ('!reference.Included', 'ConnectedWeldParts(', '.SetEquals(included)', 'included.Count < 2',
                      'Exporter.WeldExclusionReason(', '!prepared.Contains(source)', 'source.Model == null',
                      'WeldModuleAction.PendingDecision', 'WeldPartAction.PendingDecision'):
            self.assertIn(field, VALIDATE)

    def test_merge_chain_and_providers(self):
        check = method(VALIDATE, 'static void ValidateModules(')
        for term in ('WeldModuleAction.Undetermined', '!seen.Add(target)', 'target = target.MergeTarget',
                     '!all.Contains(target)', '!target.ProducesModule', '!all.Contains(dependency)',
                     '!dependency.ProducesModule'):
            self.assertIn(term, check)

    def test_required_bindings(self):
        for term in ('source.RcsThrusterCounts', 'names[group.Key].Count() != group.Value', 'UniqueField(field)',
                     'curve.Path != curve.Target.OutputPath', 'paths[curve.Path].Count() != 1',
                     'Exporter.WeldEffectTransforms', 'effect.Contributors.Any', 'CanExportWeldHatch',
                     'StaticMuWriter.WeldLadders'):
            self.assertIn(term, VALIDATE)

    def test_validate_final_text_and_edits(self):
        self.assertIn('Exporter.ValidatePreparedWeld(cfg, plan.FinalConfigText, plan.GeneratedConfigText', VALIDATE)
        self.assertIn('ValidateEditedBindings(plan, final)', VALIDATE)
        self.assertIn('cfg.GetValues("node_attach").Length > 1', VALIDATE)
        for name in ('ValidateWeldRcsConfig', 'ValidateWeldAnimationConfig', 'ValidateIgnoredWeldModules',
                     'ValidateWeldWheelConfig', 'ValidateWeldDeployableConfig', 'ValidateWeldParachuteConfig',
                     'ValidateWeldFilteredBindings', 'ValidateInstanceIgnoredWeldModules'):
            self.assertIn(name + '(', method(EXPORT, 'internal static void ValidatePreparedWeld('))
