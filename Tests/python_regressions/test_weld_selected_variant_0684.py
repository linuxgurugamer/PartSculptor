"""Integration source contracts; the Unity/KSP runtime needs an in-game test."""
import unittest
from pathlib import Path
ROOT=Path(__file__).resolve().parents[2]
SRC=(ROOT/'PartSculptor/Export/Morphed/MorphedPartExporter.cs').read_text()
SNAP=SRC.split('internal sealed class WeldVariantSnapshot',1)[1].split('internal sealed class WeldEngineModuleGroup',1)[0]
class SelectedVariant(unittest.TestCase):
    def test_per_instance_selected_stock_and_b9(self):
        for code in ('source.Variant = WeldVariantSnapshot.Capture(p, model)', 'stock.SelectedVariant', 'selected.InfoGameObjects', 'selected.Materials', 'B9PartSwitchSupport.SelectedSubtype(module)', 'WeldConfigModules(part.partInfo.partConfig)', 'n.GetValue("name") == name', 'if (selected == null) continue;'):
            self.assertIn(code, SRC)
        self.assertNotIn('variantList[', SNAP)
        self.assertNotIn('SetActive(', SNAP)
        self.assertNotIn('SetVariant(', SNAP)
    def test_selected_hierarchy_and_conflict_fallback(self):
        for code in ('parentActive && chosen', 'if (matches.Length == 1)', 'conflicts.Add(t)', 'choices.Remove(conflict)', 'source.Variant.IsActive(t)', 'weldVariant.IsActive(c.transform)', 'weldVariant.IsActive(child)', 'weldVariant.IsActive(t)'):
            self.assertIn(code,SRC)
    def test_material_isolation_and_stock_template(self):
        for code in ('weldVariant.StockMaterial(original)', 'CopySourceMaterial(selected)', 'sourceMaterialCopies.Clear()', 'new Material(original)', 'snapshot.stockMaterials.Clear()', 'ambiguousMaterials.Contains(key)', 'renderer.GetPropertyBlock(block, slot)', 'UnityEngine.Object.Destroy(snapshot)'):
            self.assertIn(code,SRC)
        self.assertIn('while (name.EndsWith(suffix, StringComparison.Ordinal))', SNAP)
    def test_log_and_weld_only(self):
        for code in ('[weld-variant]', 'weldVariant.Selections.ToArray()', 'weldVariant.Corrections.ToArray()', 'mainTexture=', 'weldVariant = null;'):
            self.assertIn(code,SRC)
if __name__=='__main__': unittest.main()
