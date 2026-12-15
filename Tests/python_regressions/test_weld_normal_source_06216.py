"""Source contracts for normal-map provenance; runtime KSP verification required."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
R = S.split('string ResolveTexture(', 1)[1].split('static void WriteWeldTextureSnapshot(', 1)[0]
class NormalSource(unittest.TestCase):
    def test_registered_file_preferred(self):
        for token in ('entry.file.fullPath', 'direct && entry.isNormalMap', 'entry.normalMap == tex', 'if (!direct && !named) continue;', 'if (verified && entry.file != null && !string.IsNullOrEmpty(entry.file.fullPath))', 'File.Exists(registeredPath)', 'registeredPath.StartsWith(prefix', 'Path.GetExtension(registeredPath)'):
            self.assertIn(token, R)
        self.assertLess(R.index('return registeredPath;'), R.index('MatchesTexture(candidate, prefix, tex, normal)'))
    def test_unverified_normal_still_rejected(self):
        self.assertIn('if (bakeSkinnedMeshes && !normal && tex is Texture2D)', R)
        self.assertIn('Normal maps require a verified source asset.', R)
        self.assertIn('[weld-texture] normal source candidate:', R)
    def test_copies_original_file(self):
        self.assertIn('File.Copy(source, Path.Combine(folder, file));', S)
        self.assertIn('(normal ? "_NRM" : "")', S)
if __name__ == '__main__': unittest.main()
