"""Stage 9.9 through 9.12 source contracts. Unity and KSP are required for runtime tests."""
import unittest
from weld_sources import FILES, ROOT, method

BUILD = (ROOT / 'Welding/WeldPlanBuilder.cs').read_text()
FUEL = (ROOT / 'FuelSwitchConfigurator/FuelSwitchConfigurator.cs').read_text()
FX = FILES['WeldEffectsProcessor']
RES = FILES['WeldResourceProcessor']
CFG = FILES['WeldConfigWriter']
MODEL = FILES['StaticMuWriter.WeldColliders']


class WeldStages078(unittest.TestCase):
    def test_private_running_groups(self):
        self.assertIn('RemapWeldTransformReferences(local, source.RcsEmitterNames[pair.Key])', FX)
        self.assertIn('RecordPlannedEffect(plan, source, effect.name, local, original.name, true)', FX)
        record = method(FX, 'static void RecordPlannedEffect(')
        self.assertLess(record.index('if (!independent)'), record.index('s.SharedEffectOwner == source'))
        self.assertIn('effect.Contributors.Contains(t.Owner) && names.Contains(t.OutputName)', record)
        self.assertIn('effect.Contributors.Contains(item.Owner) && WeldEffectReferences(item.OutputConfig)', record)

    def test_unused_and_legacy_groups(self):
        self.assertIn('if (effect.Consumers.Count == 0) plan.UnusedEffects.Add(effect)', FX)
        self.assertIn('else plan.Effects.Add(effect)', FX)
        legacy = method(FX, 'internal static void RecordLegacyWeldEffects(')
        self.assertIn('fields.Where(IsNativeEngineEffect)', legacy)
        self.assertIn('m.ProducesModule && m.ModuleName == "ModuleEngines"', legacy)
        self.assertIn('engine.Effects.Add(record)', legacy)

    def test_sources_survive_final_totals(self):
        self.assertIn('if (!welded.Contributors.Contains(p)) welded.Contributors.Add(p)', RES)
        self.assertIn('resource.Contributors.AddRange(original.Contributors)', RES)
        self.assertIn('Exporter.ResolveWeldResources(plan, final)', BUILD)
        self.assertIn('if (!seen.Add(name)) throw', RES)
        self.assertIn('ReadWeldResources(finalPart)', FILES['WeldExporter'])
        self.assertIn('ValidateWeldFuelEdits(metadata, resources)', FILES['WeldExporter'])
        self.assertIn('resources.Where(r => names.Contains(r.ResourceName))', FUEL)

    def test_fuel_alternatives_are_not_additive(self):
        self.assertIn('Volume.SetupLimit(setup)', FUEL)
        self.assertIn('setup.UsedLiters += resource.MaxAmount * volume.ResourceVolume', FUEL)
        self.assertIn('setup.UsedLiters > setup.AvailableLiters', FUEL)
        self.assertIn('if (node.name == "FSC_MANAGED") continue', FUEL)
        self.assertIn('foreach (var fuel in setups[0].Resources)', RES)
        self.assertIn('!resources.Any(r => r.ResourceName == fuel.ResourceName)', RES)
        self.assertIn('resource.ManagedByFuelSwitcher = managed.Contains(resource.ResourceName)', RES)

    def test_inventory_owner_and_dispositions(self):
        stage = method(BUILD, 'static void ProcessInventory(')
        self.assertIn('retain(largest)', RES)
        self.assertIn('m.RuntimeModule == largest', stage)
        self.assertIn('plan.RetainedInventory = target', stage)
        self.assertIn('session.SumInventories && other.Action == WeldModuleAction.Merge', stage)
        self.assertIn('other.MergeTarget = target', stage)
        self.assertIn('plan.MergedInventories.Add(other)', stage)
        self.assertIn('plan.RemovedInventories.Add(other)', stage)
        self.assertIn('Copy(plan.InventoryConfig)', CFG)

    def test_scaled_crew_and_iva(self):
        crew = method(CFG, 'internal static void ResolveWeldCrew(')
        self.assertIn('owner.AppliedCrewCapacity = p.CrewCapacity', crew)
        self.assertLess(crew.index('crewCapacity += p.CrewCapacity'), crew.index('!session.OmitInterior'))
        self.assertIn('session.InteriorSource == p && session.InteriorIndex == i', crew)
        self.assertIn('owner.RemovedInternals.Add(interiors[i])', crew)
        self.assertIn('plan.CrewCapacity.ToString', CFG)

    def test_hatch_ladders_and_seats(self):
        self.assertIn('StaticMuWriter.ResolveWeldHatch(session.ReferencePart', BUILD)
        self.assertIn('StaticMuWriter.WeldLadders(plan.Sources, plan.SelectedHatch)', BUILD)
        self.assertIn('CanRecoverInactiveHatchLadder(owner, hatch, c, original)', MODEL)
        self.assertIn('seat.OutputConfig.GetValue("seatPivotName")', BUILD)
