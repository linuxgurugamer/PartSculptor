"""Static contracts for per-part localization and source-specific weld node names."""
from pathlib import Path
import unittest
ROOT = Path(__file__).resolve().parents[2]
from weld_sources import WELDED_EXPORT, EXPORT_SOURCE, EXPORT_LOCALIZATION
E = EXPORT_SOURCE
G = (ROOT/'PartSculptor/ProceduralPartGenerator.cs').read_text()
M = (ROOT/'PartSculptor/Welding/UI/WeldedPartsWindow.cs').read_text()
class ExportLocalizationNodes(unittest.TestCase):
    def test_node_plan_and_emission_share_id_builder(self):
        self.assertIn('PlanWeldAttachmentNodes(result);', E)
        self.assertIn('string renamed = WeldStackNodeId(i, ordinal++, node);', E)
        self.assertIn('entry.OutputId = renamed;', E)
        self.assertIn('string key = node.ConfigKey;', E)
        self.assertIn('"node_stack_" + OutputId', (ROOT/'PartSculptor/Welding/WeldAttachmentPlan.cs').read_text())
        self.assertIn('source.AttachmentNodeNames.Add(node.id, renamed)', E)
    def test_node_fields_remap_at_part_and_module_scope(self):
        self.assertIn('field == "bodyLiftOnlyAttachName" || field == "attachNodeName"', E)
        self.assertIn('RemapWeldNodeReferences(copy, source.AttachmentNodeNames);', E)
        self.assertIn('RemapWeldNodeName(value, source.AttachmentNodeNames)', E)
        self.assertIn('foreach (ConfigNode child in node.nodes) RemapWeldNodeReferences(child, names)', E)
    def test_localization_written_for_all_export_paths(self):
        self.assertIn('WriteLocalizedPartConfig(temporary, name, configText, displayTitle, displayDescription);', E)
        self.assertIn('WriteLocalizedPartConfig(temporary, name, plan.FinalConfigText, plan.PartTitle, displayDescription);', WELDED_EXPORT)
        self.assertIn('WriteLocalizedPartConfig(temporary, name, cfg, title, description);', E)
        self.assertIn('Path.Combine(folder, "Localization.cfg")', EXPORT_LOCALIZATION)
        self.assertIn('SetPartDisplayField(text, "title", titleKey)', EXPORT_LOCALIZATION)
        self.assertIn('SetPartDisplayField(text, "description", descriptionKey)', EXPORT_LOCALIZATION)
        self.assertIn('AppendLine("\\ten-us")', EXPORT_LOCALIZATION)
    def test_localization_consumers_and_disclaimer(self):
        self.assertIn('ResolveExportLocalization(destination, source.config.GetValue(field))', G)
        self.assertIn('ResolveExportLocalization(folder, cfg.GetValue("title") ?? name)', M)
        self.assertIn('just right and is trained', E)
        self.assertNotIn('just right right', E)
        self.assertIn('https://github.com/linuxgurugamer/PartSculptor/issues/new', E)
        self.assertIn('RestoreWeldDescription(part.description)', M)
    def test_fixed_organizer(self):
        self.assertNotIn('VABOrganizerHelper', E)
        self.assertIn('if (IsExportOrganizerNode(node)) cfg.RemoveNode(node);', EXPORT_LOCALIZATION)
        self.assertIn('AddValue("organizerSubcategory", "morphed")', EXPORT_LOCALIZATION)
