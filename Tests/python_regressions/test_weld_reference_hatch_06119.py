"""Source integration checks; IMGUI rendering and MU export require KSP."""
from pathlib import Path
import unittest

S = (Path(__file__).resolve().parents[2] / 'PartSculptor/MorphedPartExporter.cs').read_text()

def section(a, b):
    return S.split(a, 1)[1].split(b, 1)[0]

class WeldReferenceHatch(unittest.TestCase):
    def test_reference_priority_is_owned_and_prefers_supported_primary(self):
        h = section('internal static Collider ReferenceWeldHatch(', 'internal static Collider ResolveWeldHatch(')
        self.assertIn('OwnedEvaCollider(anchor, c.transform)', h)
        self.assertIn('c.transform == anchor.airlock && CanExportWeldHatch(c)', h)
        self.assertIn('owned.FirstOrDefault(CanExportWeldHatch) ?? owned.FirstOrDefault()', h)
    def test_automatic_choice_and_invalidation(self):
        r = section('static void RefreshWeldHatches()', 'static bool DrawWeldHatches(')
        self.assertIn('ReferenceWeldHatch(weldAnchor, live)', r)
        self.assertIn('referenceWeldHatch != preferred', r)
        self.assertIn('selectedWeldHatch = referenceWeldHatch != null ? referenceWeldHatch :', r)
        self.assertIn('live.Count == 1 ? live[0] : null', r)
        self.assertIn('++weldRevision;', r)
    def test_reference_choice_hides_list_and_static_omits_hatches(self):
        d = section('static bool DrawWeldHatches(', 'static GUIStyle HatchCheckboxStyle()')
        self.assertIn('if (RemoveWeldIVAAndCrew || weldHatches.Count == 0) return false;', d)
        self.assertLess(d.index('return unsupported;'), d.index('for (int i = 0;'))
        self.assertIn('Hatch available on another part:', d)
    def test_preview_and_export_enforce_same_priority(self):
        r = section('internal static Collider ResolveWeldHatch(', 'void PrepareDetachedEvaColliders(')
        self.assertIn('if (staticOnly) return null;', r)
        self.assertIn('Collider preferred = ReferenceWeldHatch(anchor, hatches);', r)
        self.assertIn('Collider retained = preferred != null ? preferred :', r)
        self.assertIn('preferred == null && hatches.Count > 1 && selected == null', r)
        self.assertEqual(S.count('StaticMuWriter.ResolveWeldHatch(anchor, parts, removeFunctionality && !keepIVAAndCrew, selectedHatch)'), 2)
    def test_checkbox_and_label_are_separate(self):
        d = section('static bool DrawWeldHatches(', 'static GUIStyle HatchCheckboxStyle()')
        self.assertIn('using (new GUILayout.HorizontalScope())', d)
        self.assertIn('GUILayout.Toggle(chosen, "", checkboxStyle, GUILayout.Width(24f), GUILayout.Height(24f), GUILayout.ExpandWidth(false), GUILayout.ExpandHeight(false))', d)
        self.assertIn('StaticMuWriter.WeldHatchLabel(hatch, weldCandidates), labelStyle, GUILayout.ExpandWidth(true)', d)
        self.assertIn('clicked && !chosen', d)
    def test_label_has_no_toggle_background(self):
        c = section('static GUIStyle HatchCheckboxStyle()', 'static GUIStyle HatchToggleStyle()')
        self.assertIn('new GUIStyle(GUI.skin.toggle)', c)
        self.assertIn('fixedWidth = 24f, fixedHeight = 24f', c)
        l = section('static GUIStyle HatchToggleStyle()', 'static string WeldConfigBasis()')
        self.assertIn('new GUIStyle(GUI.skin.label)', l)
        self.assertNotIn('GUI.skin.toggle', l)
        self.assertIn('state.background = null', l)
        self.assertIn('style.onNormal, style.onHover, style.onActive, style.onFocused', l)

if __name__ == '__main__': unittest.main()
