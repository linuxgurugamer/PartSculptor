"""Source contracts for the KSP underscore-delimited stack-node parsing regression."""
from pathlib import Path
import re
import unittest
ROOT = Path(__file__).resolve().parents[2]
from weld_sources import EXPORT_SOURCE
E = EXPORT_SOURCE
class WeldStackIds(unittest.TestCase):
    def test_generator_uses_alphanumeric_tokens(self):
        b = E.split('static string WeldStackNodeId(',1)[1].split('static void PlanWeldAttachmentNodes(',1)[0]
        self.assertIn('"[^A-Za-z0-9]+", ""', b)
        self.assertIn('"n" +', b)
        self.assertIn('"x" + id', b)
        self.assertNotIn('+ "_" +', b)
    def test_shared_plan_and_emission(self):
        self.assertIn('WeldStackNodeId(i, ordinal++, node)', E)
        self.assertIn('entry.OutputId = renamed;', E)
        self.assertIn('string key = node.ConfigKey;', E)
        self.assertIn('"node_stack_" + OutputId', (ROOT/'PartSculptor/Welding/WeldAttachmentPlan.cs').read_text())
        self.assertIn('source.AttachmentNodeNames.Add(node.id, renamed)', E)
    def test_final_validation_before_body_lift(self):
        b = E.split('static void ValidateWeldStackNodeIds(',1)[1].split('static string ValidateWeldBodyLiftAttachment(',1)[0]
        self.assertIn('field.name.Substring(prefix.Length)', b)
        self.assertIn('Regex.IsMatch(id, "^[A-Za-z0-9]+$")', b)
        self.assertIn('!ids.Add(id)', b)
        self.assertIn('throw new InvalidOperationException', b)
        self.assertIn('ValidateWeldStackNodeIds(cfg);\n            string validatedBodyLift', E)
    def test_reported_parse_collision_and_new_format(self):
        def stock_id(key): return key.split('_')[2]
        self.assertEqual(stock_id('node_stack_p0_0_bottom'), stock_id('node_stack_p0_1_top'))
        ids = [f'p{i}n{j}x'+re.sub(r'[^A-Za-z0-9]+','',name) for i,j,name in [(0,0,'bottom'),(0,1,'top'),(1,0,'top_aux'),(1,1,'top-aux')]]
        self.assertEqual(len(set(ids)),len(ids))
        self.assertEqual([stock_id('node_stack_'+x) for x in ids],ids)
    def test_cargo_and_lifting_surface_references_use_shared_map(self):
        self.assertIn('RemapWeldNodeReferences(copy, source.AttachmentNodeNames);', E)
        self.assertIn('"nodeInnerAftID", "nodeInnerForeID", "nodeOuterAftID", "nodeOuterForeID"', E)
        self.assertIn('RemapWeldNodeName(old, source.AttachmentNodeNames)', E)
