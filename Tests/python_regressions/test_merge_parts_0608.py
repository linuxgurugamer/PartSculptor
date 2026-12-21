"""Static integration contracts for weld. Actual MU parsing and KSP tests are manual."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
from weld_sources import WELDED_EXPORT, method, EXPORT_SOURCE, EXPORT_PATHS
SRC = EXPORT_SOURCE + '\n' + EXPORT_PATHS
PREP = SRC.split('static List<WeldSource> PrepareWeld(',1)[1].split('static Vector3 WeldPoint',1)[0]
CFG = method(SRC, 'static ConfigNode BuildWeldedConfig(') + method(SRC, 'static void CollectWeldResources(') + method(SRC, 'static void WriteWeldResources(')
WRITE = SRC.split('internal void SaveWelded(',1)[1].split('static void F(',1)[0]
EXPORT = WELDED_EXPORT
class WeldParts0608(unittest.TestCase):
    def test_editor_selection_and_static_confirmation(self):
        for text in ('public void WeldParts()', 'session.SelectedParts.Add(anchor)', 'SelectBranch(session.ReferencePart, eligible)', 'bool acknowledged = (!hasFunctionality || confirmWeldWarning);', 'GUI.enabled = enabled && acknowledged && draft.CanExport && draft.SessionRevision == session.Revision', 'window = ClickThruBlocker.GUIWindow(WindowId, window, DrawWeld', '"_Welded" : "_Welded_"'):
            self.assertIn(text, SRC)
        self.assertNotIn('GUILayout.Button("Weld parts..."', (ROOT/'PartSculptor/PartSculptorControlsWindow.cs').read_text())
        self.assertIn('guiName = "Weld parts..."', SRC)
    def test_connected_and_current_selection(self):
        for text in ('parts.Count < 2', 'selected.Count != parts.Count', 'vessel.Contains(p)', 'ConnectedWeldParts(anchor, selected, true)', 'reached.Count != parts.Count'):
            self.assertIn(text, PREP)
    def test_reference_pose_and_live_models(self):
        for text in ('Quaternion.Inverse(anchor.transform.rotation)', 'inverse * (p.transform.position - anchor.transform.position)', 'inverse * p.transform.rotation', 'p.transform.lossyScale - Vector3.one', 'GetWeldMorph(model, syncColliders)'):
            self.assertIn(text, PREP)
        self.assertIn('source.Position + source.Rotation * point', SRC)
        self.assertIn('source.Rotation * node.orientation', SRC)
    def test_internal_nodes_and_surface_limit(self):
        for token in ('InternalNode(node, selected)', 'SnapshotNode(source, srf, selected, true)',
                      '.Count(n => n.Surface && n.ExternallyAttached) > 1', 'WeldStackNodeId(i, ordinal++, node)'):
            self.assertIn(token, SRC)
        for text in ('source.Attachments.Where(n => n.Include)', 'MultipleWeldSurfaces(sources)',
                     'AddWeldedNode(cfg, surfaceSource, surfaceNode)'):
            self.assertIn(text, CFG)
    def test_combined_mass_cost_and_resources(self):
        for text in ('source.Mass += mm.GetModuleMass(baseMass, situation)', 'source.DryCost += cm.GetModuleCost((float)baseCost, situation)', 'baseCost -= r.amount * r.info.unitCost'):
            self.assertIn(text, PREP)
        for text in ('mass = plan.DryMass, cost = plan.DryCost + plan.SourceResourceCost;', 'center += (float)source.Mass * WeldPoint', 'welded.Amount += r.amount; welded.Capacity += r.maxAmount;', 'welded.Flow &= r.flowState;', 'cost += r.Cost;', '"CrewCapacity", plan.CrewCapacity.ToString(CultureInfo.InvariantCulture)'):
            self.assertIn(text, CFG)
        self.assertNotIn('Copy(choice.Config)', CFG)
    def test_shared_mu_assets_and_each_model(self):
        for text in ('part = source.Part; morph = source.Morph;', 'source.Wrapper.Position, source.Wrapper.Rotation, source.Wrapper.Scale', 'WriteObject(w, source.Model)', 'ValidateGeometry(beforeRender, beforeSolid)', 'w.Write(Materials)', 'w.Write(Textures)'):
            self.assertIn(text, WRITE)
        self.assertEqual(WRITE.count('w.Write(Materials)'), 1)
        self.assertEqual(WRITE.count('w.Write(Textures)'), 1)
    def test_preview_and_atomic_export(self):
        self.assertIn('string generated = WeldConfigText()', SRC)
        self.assertIn('NameInUse(name, parent)', EXPORT)
        self.assertIn('WeldPlanValidator.ValidateEditedConfig(edited, plan.PartName, plan.ExportDirectory)', SRC)
        self.assertIn('plan.FinalConfigText, plan.PartTitle', WELDED_EXPORT)
        self.assertLess(EXPORT.index('writer.SaveWelded'), EXPORT.index('WriteLocalizedPartConfig'))
        self.assertLess(EXPORT.index('WriteLocalizedPartConfig'), EXPORT.index('Directory.Move'))
        self.assertIn('Directory.Delete(temporary, true)', EXPORT)
