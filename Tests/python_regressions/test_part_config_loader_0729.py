"""Source integration checks for original file snapshots and weld isolation."""
import unittest
from weld_sources import ROOT, FILES, method

LOADER = FILES['PartConfigLoader']
CACHE = (ROOT/'Welding/WeldConfigCache.cs').read_text()
PREP = FILES['WeldPlan']


class OriginalConfig0729(unittest.TestCase):
    def test_no_single_export_plan_in_weld_loading(self):
        project = (ROOT/'PartSculptor.csproj').read_text()
        for name in ('OriginalPartConfig', 'PartConfigLoader'):
            self.assertIn('Compile Include="Export\\' + name + '.cs"', project)
        for source in (LOADER, CACHE, PREP, FILES['WeldDiagnostics']):
            self.assertNotIn('ExportPlan', source)
        self.assertIn('internal OriginalPartConfig Original(Part part)', CACHE)
        self.assertIn('original = PartConfigLoader.Resolve(part.partInfo, path, file.Text, file.Root)', CACHE)

    def test_fresh_single_part_read(self):
        load = method(LOADER, 'internal static OriginalPartConfig LoadOriginal(')
        self.assertIn('string text = ReadText(path);', load)
        self.assertIn('ParseOriginalFile(path, text)', load)
        self.assertNotIn('WeldConfigCache', LOADER)
        for target, field in [('Source','Config'), ('OriginalConfigPath','FilePath'), ('OriginalFileText','FileText')]:
            self.assertIn('plan.'+target+' = originalConfig.'+field+';', FILES['MorphedPartExporter'])

    def test_comment_only_and_strict_loading(self):
        comment = method(CACHE, 'internal OriginalPartConfig CommentsOnly(')
        self.assertIn('Read(path).Text, null', comment)
        self.assertNotIn('ParseOriginalFile', comment)
        self.assertIn('useOriginalConfig ? configs.Original(p) : configs.CommentsOnly(p)', PREP)
        self.assertIn('source.OriginalText = original.FileText;', PREP)
        self.assertIn('if (useOriginalConfig) throw new InvalidOperationException', PREP)
        self.assertIn('source.Config = useOriginalConfig ? original.Config : p.partInfo.partConfig;', PREP)
        self.assertLess(PREP.index('source.InputConfig = source.Config;'), PREP.index('source.Config = Copy(source.InputConfig);'))
