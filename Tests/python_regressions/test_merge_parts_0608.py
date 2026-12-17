"""Static integration contracts for weld. Actual MU parsing and KSP tests are manual."""
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
from weld_sources import method, EXPORT_SOURCE
SRC = EXPORT_SOURCE
PREP = SRC.split('static List<WeldSource> PrepareWeld(',1)[1].split('static Vector3 WeldPoint',1)[0]
CFG = method(SRC, 'static ConfigNode BuildWeldedConfig(') + method(SRC, 'static void CollectWeldResources(') + method(SRC, 'static void WriteWeldResources(')
WRITE = SRC.split('internal void SaveWelded(',1)[1].split('static void F(',1)[0]
EXPORT = SRC.split('internal static string ExportWelded(',1)[1].split('internal sealed partial class StaticMuWriter',1)[0]
class WeldParts0608(unittest.TestCase):
    def test_editor_selection_and_static_confirmation(self):
        for text in ('public void WeldParts()', 'weldSelection.Add(anchor)', 'SelectBranch(weldAnchor, eligible)', 'weldSelection.Count >= 2 && (!hasFunctionality || confirmWeldWarning)', 'window = ClickThruBlocker.GUIWindow(WindowId, window, DrawWeld', '"_Welded" : "_Welded_"'):
            self.assertIn(text, SRC)
        self.assertNotIn('GUILayout.Button("Weld parts..."', (ROOT/'PartSculptor/PartSculptorControlsWindow.cs').read_text())
        self.assertIn('guiName = "Weld parts..."', SRC)
    def test_connected_and_current_selection(self):
        for text in ('parts.Count < 2', 'selected.Count != parts.Count', 'EditorLogic.fetch.ship.parts.Contains(p)', 'ConnectedWeldParts(anchor, selected)', 'reached.Count != parts.Count'):
            self.assertIn(text, PREP)
    def test_reference_pose_and_live_models(self):
        for text in ('Quaternion.Inverse(anchor.transform.rotation)', 'inverse * (p.transform.position - anchor.transform.position)', 'inverse * p.transform.rotation', 'p.transform.lossyScale - Vector3.one', 'GetWeldMorph(model, syncColliders)'):
            self.assertIn(text, PREP)
        self.assertIn('source.Position + source.Rotation * point', SRC)
        self.assertIn('source.Rotation * node.orientation', SRC)
    def test_internal_nodes_and_surface_limit(self):
        for text in ('InternalNode(node, selected)', 'InternalNode(surface, selected)', 'externalSurfaceCount > 1', '"node_stack_" + WeldStackNodeId(i, nodeIndex++, node)', 'surfaceSource.Part.srfAttachNode'):
            self.assertIn(text, CFG)
    def test_combined_mass_cost_and_resources(self):
        for text in ('source.Mass += mm.GetModuleMass(baseMass, situation)', 'source.DryCost += cm.GetModuleCost((float)baseCost, situation)', 'baseCost -= r.amount * r.info.unitCost'):
            self.assertIn(text, PREP)
        for text in ('mass += source.Mass; cost += source.DryCost;', 'center += (float)source.Mass * WeldPoint', 'welded.Amount += r.amount; welded.Capacity += r.maxAmount;', 'welded.Flow &= r.flowState;', 'cost += r.Cost;', '"CrewCapacity", crewCapacity.ToString(CultureInfo.InvariantCulture)'):
            self.assertIn(text, CFG)
        self.assertNotIn('Copy(choice.Config)', CFG)
    def test_shared_mu_assets_and_each_model(self):
        for text in ('part = source.Part; morph = source.Morph;', 'source.Position, source.Rotation, Vector3.one', 'WriteObject(w, source.Model)', 'ValidateGeometry(beforeRender, beforeSolid)', 'w.Write(Materials)', 'w.Write(Textures)'):
            self.assertIn(text, WRITE)
        self.assertEqual(WRITE.count('w.Write(Materials)'), 1)
        self.assertEqual(WRITE.count('w.Write(Textures)'), 1)
    def test_preview_and_atomic_export(self):
        self.assertIn('welding ? WeldConfigText() : owner.PreviewExportConfig(name, plan)', SRC)
        self.assertIn('NameInUse(name, parent)', EXPORT)
        self.assertIn('ValidateEditedConfig(editedConfig, name, welded: true)', EXPORT)
        self.assertIn('string.Equals(configText, editBaseline, StringComparison.Ordinal)', EXPORT)
        self.assertLess(EXPORT.index('writer.SaveWelded'), EXPORT.index('WriteLocalizedPartConfig'))
        self.assertLess(EXPORT.index('WriteLocalizedPartConfig'), EXPORT.index('Directory.Move'))
        self.assertIn('Directory.Delete(temporary, true)', EXPORT)
