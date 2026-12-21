"""Source contracts for texture-first live welding; not KSP runtime tests."""
import unittest
from pathlib import Path
R = Path(__file__).resolve().parents[2]
L = (R/'PartSculptor/Welding/Runtime/WeldedRuntimeLoader.cs').read_text()
T = L.split('IEnumerator RegisterTextures(',1)[1].split('IEnumerator Register(',1)[0]
P = L.split('IEnumerator Register(string name, string destination)',1)[1]

class WeldTexturePhase(unittest.TestCase):
    def test_texture_phase_precedes_model_and_part_config(self):
        self.assertLess(P.index('yield return RegisterTextures(url, destination);'), P.index('CreateLoader("DatabaseLoaderModel_MU")'))
        self.assertLess(P.index('CreateLoader("DatabaseLoaderModel_MU")'), P.index('RegisterFile(url + "/part", cfgPath)'))
    def test_preflight_and_all_file_records_first(self):
        self.assertLess(T.index('!names.Add(textureUrl)'), T.index('files.Add(path, RegisterFile(textureUrl, path))'))
        self.assertLess(T.index('files.Add(path, RegisterFile(textureUrl, path))'), T.index('yield return LoadAsset(assetLoader, file, path)'))
    def test_texture_identity_and_metadata_before_publish(self):
        for token in ('texture.file = file;', 'texture.name = textureUrl;', 'texture.texture.name = textureUrl;'):
            self.assertLess(T.index(token), T.index('database.databaseTexture.Add(texture)'))
    def test_whole_batch_published_before_lookup(self):
        self.assertLess(T.index('database.databaseTexture.Add(texture)'), T.index('foreach (var texture in registeredTextures)'))
        for token in ('database.GetTextureInfo(textureUrl)', 'database.GetTextureInfoIn(url + "/model", stem)', 'database.GetTexture(textureUrl, normal)', 'database.GetTextureIn(url + "/model", stem, normal)', 'resolved == null || modelRelative != resolved', 'stem.EndsWith("_NRM", StringComparison.OrdinalIgnoreCase)'):
            self.assertIn(token, T)
    def test_lookup_failure_aborts_before_model(self):
        self.assertIn('throw new InvalidOperationException("Texture not resolvable by GameDatabase before MU load:', T)
        self.assertIn('all " + registeredTextures.Count + " exported textures ready; loading MU next', T)
    def test_published_assets_survive_cached_lookup_failure(self):
        self.assertIn('if (assetLookupsStarted)', L)
        self.assertIn('Keeping published assets until restart', L)
        self.assertIn('assetLookupsStarted = false;', L)
        self.assertLess(T.index('assetLookupsStarted = true;'), T.index('var direct = database.GetTextureInfo(textureUrl);'))

if __name__ == '__main__': unittest.main()
