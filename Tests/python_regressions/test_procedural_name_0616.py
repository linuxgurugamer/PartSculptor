"""Regression contract for the generator window's non-shadowing name field."""
import re
import unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
WINDOW=(ROOT/'PartSculptor/ProceduralPartGenerator.cs').read_text().split('internal sealed class ProceduralPartWindow',1)[1].split('internal static class GeneratedEditorPart',1)[0]

class ProceduralName0616(unittest.TestCase):
    def test_export_name_does_not_hide_unity_object_name(self):
        self.assertNotRegex(WINDOW,r'\bstring\s+name\s*=')
        for text in ('string exportPartName="ProceduralPart"','exportPartName=GUILayout.TextField(exportPartName,80)','PartExportPaths.SuggestName(null, PartExportKind.Generated)','BuildGeneratedConfigText(preview,exportPartName,fuelConfig)','GeneratedPartValidator.Validate(draft, exportPartName)','NameError(exportPartName)','pendingName=exportPartName'):
            self.assertIn(text,WINDOW)
        self.assertIn('texture.name=',WINDOW)
