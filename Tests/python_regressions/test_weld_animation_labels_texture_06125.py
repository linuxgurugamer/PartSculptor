"""Source contracts for duplicate PAW labels and live texture fallback."""
import unittest
from pathlib import Path
S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()
PLAN = S.split('static void PlanWeldAnimations(', 1)[1].split('static void NumberWeldAnimationActions(', 1)[0]
LABEL = S.split('static void NumberWeldAnimationActions(', 1)[1].split('static void PlanWeldCargoBays(', 1)[0]
INDEX = S.split('int TextureIndex(', 1)[1].split('static readonly string[] TextureExtensions', 1)[0]
RESOLVE = S.split('string ResolveTexture(', 1)[1].split('static void WriteWeldTextureSnapshot(', 1)[0]
CAPTURE = S.split('static void WriteWeldTextureSnapshot(', 1)[1].split('static bool MatchesTexture(', 1)[0]
class WeldLabelsAndTextures(unittest.TestCase):
    def test_number_is_same_as_allocated_clip_suffix(self):
        self.assertIn('bool duplicate = nameCounts[name] > 1;', PLAN)
        self.assertIn('if (duplicate) duplicateNumber = suffix;', PLAN)
        self.assertIn('if (duplicateNumber > 0)\n                    NumberWeldAnimationActions(group, definition, duplicateNumber);', PLAN)
    def test_all_three_labels_and_localization(self):
        for name in ('startEventGUIName', 'endEventGUIName', 'actionGUIName'):
            self.assertIn('"'+name+'"', LABEL)
        self.assertIn('string suffix = " (" + number.ToString(CultureInfo.InvariantCulture) + ")";', LABEL)
        self.assertIn('label = ResolveDisplayText(label);', LABEL)
        self.assertIn('while (definition.HasValue(field)) definition.RemoveValue(field);', LABEL)
        self.assertIn('definition.AddValue(field, LocalizationValue(label + suffix));', LABEL)
    def test_verified_source_preferred(self):
        self.assertIn('if (source != null)', INDEX)
        self.assertIn('File.Copy(source, Path.Combine(folder, file));', INDEX)
        self.assertIn('entry.texture != tex', RESOLVE)
        self.assertIn('MatchesTexture(candidate, prefix, tex, normal)', RESOLVE)
    def test_color_only_weld_fallback(self):
        self.assertIn('if (bakeSkinnedMeshes && !normal && tex is Texture2D)\n                return null;', RESOLVE)
        self.assertIn('Normal maps require a verified source asset.', RESOLVE)
        self.assertIn('file = stem + ".png";', INDEX)
        self.assertIn('WriteWeldTextureSnapshot(tex, Path.Combine(folder, file));', INDEX)
    def test_gpu_readback_preserves_alpha_and_dimensions(self):
        for token in ('RenderTexture.GetTemporary(source.width, source.height', 'RenderTextureFormat.ARGB32', 'Graphics.Blit(source, target)', 'TextureFormat.RGBA32', 'snapshot.ReadPixels', 'snapshot.EncodeToPNG()', 'File.WriteAllBytes(destination, png)', '[weld-texture] captured live texture'):
            self.assertIn(token, CAPTURE)
    def test_cleanup_even_on_failure(self):
        for token in ('finally', 'RenderTexture.active = previous;', 'GL.sRGBWrite = previousSrgb;', 'RenderTexture.ReleaseTemporary(target);', 'UnityEngine.Object.Destroy(snapshot);'):
            self.assertIn(token, CAPTURE)
    def test_generated_texture_name_need_not_be_file_path(self):
        self.assertIn('catch (ArgumentException)', RESOLVE)
        self.assertIn('if (!string.IsNullOrEmpty(stem))', RESOLVE)
if __name__ == '__main__': unittest.main()
