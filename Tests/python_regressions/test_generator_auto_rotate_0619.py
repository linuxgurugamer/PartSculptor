"""Source contracts for wireframe-only automatic rotation."""
import unittest
from pathlib import Path

SOURCE = (Path(__file__).resolve().parents[2] / 'PartSculptor/ProceduralPartGenerator.cs').read_text()
WINDOW = SOURCE.split('internal sealed class ProceduralPartWindow', 1)[1]

class GeneratorAutoRotate0619(unittest.TestCase):
    def test_toggle_defaults_off_and_is_beside_preview(self):
        self.assertIn('bool autoRotate;', WINDOW)
        self.assertLess(WINDOW.index('GUILayout.Label("Wireframe preview")'), WINDOW.index('autoRotate=GUILayout.Toggle(autoRotate,"Auto-rotate")'))
        self.assertLess(WINDOW.index('autoRotate=GUILayout.Toggle'), WINDOW.index('DrawWireframe(view)'))

    def test_rotation_advances_once_per_frame_independent_of_placement(self):
        update = WINDOW.split('void Update()', 1)[1].split('IEnumerator InstantiateGenerated', 1)[0]
        self.assertIn('const float AutoRotateDegreesPerSecond=12f;', WINDOW)
        self.assertIn('if(visible&&!configOpen&&autoRotate&&preview!=null&&!instantiating&&pendingPrimitive==null)', update)
        advance = 'rotation=Mathf.Repeat(rotation+AutoRotateDegreesPerSecond*Time.unscaledDeltaTime,360f);'
        self.assertEqual(WINDOW.count(advance), 1)
        self.assertLess(update.index(advance), update.index('if(pendingPrimitive==null||instantiating)return;'))

    def test_manual_slider_enabled_only_when_auto_rotation_off(self):
        self.assertIn('GUI.enabled=rotationEnabled&&!autoRotate;\n            rotation=GUILayout.HorizontalSlider(rotation,0,360);\n            GUI.enabled=rotationEnabled;', WINDOW)
        key = WINDOW.split('string Key()', 1)[1].split('void Refresh()', 1)[0]
        self.assertNotIn('rotation', key)
        self.assertNotIn('autoRotate', key)
        self.assertIn('Quaternion.Euler(22,rotation,0)', WINDOW)
