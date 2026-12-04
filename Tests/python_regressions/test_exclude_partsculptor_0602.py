"""Opt-out marker and export source contracts; runtime loading requires KSP."""
import re
import unittest
from pathlib import Path
ROOT = Path(__file__).resolve().parents[2]
MAIN = (ROOT/'PartSculptor/PartSculptor.cs').read_text()
EXPORT = (ROOT/'PartSculptor/MorphedPartExporter.cs').read_text()
PATCH = (ROOT/'GameData/PartSculptor/Patches/PartSculptor.cfg').read_text()

class ExcludePartSculptor0602(unittest.TestCase):
    def test_marker_is_empty_public_partmodule(self):
        self.assertRegex(MAIN, r'public class ExcludePartSculptor : PartModule\s*\{\s*\}')
        self.assertIn('Compile Include="PartSculptor.cs"', (ROOT/'PartSculptor/PartSculptor.csproj').read_text())

    def test_universal_patch_respects_marker_and_old_exports(self):
        rule = next(line for line in PATCH.splitlines() if line.startswith('@PART[*]:HAS['))
        self.assertIn('!MODULE[ExcludePartSculptor]', rule)
        self.assertIn('~PartSculptorBakedExport[true]', rule)

    def test_exports_do_not_add_opt_out_markers(self):
        for start, end in [('static ConfigNode BuildConfig(', 'static void AddNode('),
                           ('static ConfigNode BuildWeldedConfig(', 'static string WeldedText')]:
            config = EXPORT.split(start, 1)[1].split(end, 1)[0]
            self.assertNotIn('AddValue("name", "ExcludePartSculptor")', config)
            self.assertNotIn('AddValue("PartSculptorBakedExport"', config)
        self.assertIn('key == "PartSculptorBakedExport"', EXPORT)
        self.assertIn('return SkipValue(key)', EXPORT)

    def test_preview_no_longer_requires_opt_out(self):
        validate = EXPORT.split('internal static void ValidateEditedConfig(',1)[1].split('static ConfigNode Copy',1)[0]
        self.assertNotIn('markers != 1', validate)
        self.assertNotIn('Keep the ExcludePartSculptor', validate)
        self.assertIn('else if (markers > 1)', validate)
        self.assertIn('else if (Baked.Contains(type))', validate)

    def test_existing_marker_not_copied_or_rejected(self):
        baked = EXPORT.split('static readonly HashSet<string> Baked',1)[1].split(';',1)[0]
        self.assertIn('"ExcludePartSculptor"', baked)
        self.assertIn('if (Baked.Contains(type)) continue;', EXPORT)
        self.assertIn('!Baked.Contains(m.moduleName)', EXPORT)
