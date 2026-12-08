"""Static contracts for per-part localization and source-specific weld node names."""
from pathlib import Path
import unittest
ROOT = Path(__file__).resolve().parents[2]
E = (ROOT/'PartSculptor/MorphedPartExporter.cs').read_text()
G = (ROOT/'PartSculptor/ProceduralPartGenerator.cs').read_text()
M = (ROOT/'PartSculptor/WeldedPartsWindow.cs').read_text()
class ExportLocalizationNodes(unittest.TestCase):
    def test_node_plan_and_emission_share_id_builder(self):
        self.assertIn('PlanWeldAttachmentNodes(result);', E)
        self.assertIn('string renamed = WeldStackNodeId(i, ordinal++, node);', E)
        self.assertIn('"node_stack_" + WeldStackNodeId(i, nodeIndex++, node)', E)
        self.assertIn('source.AttachmentNodeNames.Add(node.id, renamed)', E)
    def test_node_fields_remap_at_part_and_module_scope(self):
        self.assertIn('field == "bodyLiftOnlyAttachName" || field == "attachNodeName"', E)
        self.assertIn('RemapWeldNodeReferences(copy, source.AttachmentNodeNames);', E)
        self.assertIn('RemapWeldNodeName(value, source.AttachmentNodeNames)', E)
        self.assertIn('foreach (ConfigNode child in node.nodes) RemapWeldNodeReferences(child, names)', E)
    def test_localization_written_for_all_export_paths(self):
        self.assertIn('WriteLocalizedPartConfig(temporary, name, configText, displayTitle, displayDescription);', E)
        self.assertIn('WriteLocalizedPartConfig(temporary, name, configText, title, displayDescription);', E)
        self.assertIn('WriteLocalizedPartConfig(temporary, name, cfg, title, description);', E)
        self.assertIn('Path.Combine(folder, "Localization.cfg")', E)
        self.assertIn('SetPartDisplayField(text, "title", titleKey)', E)
        self.assertIn('SetPartDisplayField(text, "description", descriptionKey)', E)
        self.assertIn('AppendLine("\\ten-us")', E)
    def test_localization_consumers_and_disclaimer(self):
        self.assertIn('ResolveExportLocalization(destination, source.config.GetValue(field))', G)
        self.assertIn('ResolveExportLocalization(folder, cfg.GetValue("title") ?? name)', M)
        self.assertIn('just right and is trained', E)
        self.assertNotIn('just right right', E)
        self.assertIn('https://github.com/linuxgurugamer/PartSculptor/issues/new', E)
        self.assertIn('RestoreWeldDescription(part.description)', M)
    def test_fixed_organizer(self):
        self.assertNotIn('VABOrganizerHelper', E)
        self.assertIn('if (IsExportOrganizerNode(node)) cfg.RemoveNode(node);', E)
        self.assertIn('AddValue("organizerSubcategory", "morphed")', E)
