"""Source-level contracts; actual KSP part and texture loading require runtime tests."""
import unittest
from pathlib import Path
from weld_sources import EXPORT_SOURCE, ROOT
S = EXPORT_SOURCE
C = (ROOT / 'Welding/WeldRules.cs').read_text()
R = S.split('string ResolveTexture(', 1)[1].split('string ResolveQualifiedNormalSource(', 1)[0]
F = S.split('string ResolveQualifiedNormalSource(', 1)[1].split('static void WriteWeldTextureSnapshot(', 1)[0]
class WeldCompoundNormalUrl(unittest.TestCase):
    def test_runtime_prefab_and_patched_compound_declarations(self):
        for token in ('type = type.BaseType', 'MatchesPartClass(part)', 'MatchesPartClass(info.partPrefab)', 'config.GetValues(ConfigKey)', 'MatchPart(part, compoundRules)'):
            self.assertIn(token, C)
        config = (ROOT.parent / 'GameData/PartSculptor/Rules.cfg').read_text()
        for token in ('partClass = CompoundPart', 'partName = fuelLine', 'partConfig = module:CompoundPart'):
            self.assertIn(token, config)
        self.assertIn('WeldRules.Find(name?.Trim())?.Handler == "Compound"', S)
        self.assertIn('draft.Selection.Compounds.Count != 0', S)
    def test_visual_only_omits_patched_controllers(self):
        block = S.split('source.CompoundVisualOnly = HasWeldCompound(p);', 1)[1].split('ApplySourceInstanceIgnores(', 1)[0]
        self.assertLess(S.index('source.Config = Copy(source.InputConfig);'), S.index('source.CompoundVisualOnly = HasWeldCompound(p);'))
        for token in ('if (source.CompoundVisualOnly)', 'source.Config.RemoveNode(module)', 'source.Config.RemoveNode(effects)', 'source.WorkingModuleSlots = new ConfigNode[0]'):
            self.assertIn(token, block)
        self.assertIn('HasWeldVisualOnlyPart(part) || HasWeldCompound(part)', S)
    def test_normal_fallback_only_after_identity(self):
        self.assertLess(R.index('MatchesTexture(candidate, prefix, tex, normal)'), R.index('ResolveQualifiedNormalSource(url, prefix)'))
        self.assertLess(R.index('ResolveQualifiedNormalSource(url, prefix)'), R.index('Directory.EnumerateFiles(gameData'))
        self.assertIn('if (normal)\n            {\n                string namedSource', R)
        self.assertIn('if (bakeSkinnedMeshes && !normal && tex is Texture2D)', R)
    def test_no_basename_or_ambiguous_source_guess(self):
        for token in ("url.IndexOf('/') < 0", 'segment == ".."', 'assetPath.StartsWith(prefix', 'registeredPath.StartsWith(prefix', 'File.Exists(assetPath + ext)', 'entry.file.url, assetUrl', 'candidates.Count == 1', 'source candidates=', 'return null;'):
            self.assertIn(token, F)
        self.assertNotIn('Directory.EnumerateFiles', F)
        self.assertIn('File.Copy(source, Path.Combine(folder, file));', S)
if __name__ == '__main__': unittest.main()
