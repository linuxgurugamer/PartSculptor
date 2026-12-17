"""Source contracts for the shared export/weld material shader allowlist."""
import unittest
from pathlib import Path

from weld_sources import EXPORT_SOURCE
SRC = EXPORT_SOURCE

class DepthMaskExport0658(unittest.TestCase):
    def test_shader_allowlist(self):
        self.assertIn('shader == null || (!shader.name.StartsWith("KSP/", StringComparison.Ordinal) && !string.Equals(shader.name, "DepthMask", StringComparison.OrdinalIgnoreCase))', SRC)
        self.assertIn('throw new InvalidOperationException("Unsupported material shader:', SRC)

    def test_shared_writer_preserves_shader_name(self):
        self.assertEqual(SRC.count('foreach (Material material in materials) WriteMaterial(w, material);'), 2)
        self.assertIn('w.Write(m.name); w.Write(shader.name);', SRC)
