"""Source checks for the successful runtime insertion guidance."""
import unittest
from pathlib import Path
R = Path(__file__).resolve().parents[2]
L = (R/'PartSculptor/Welding/Runtime/WeldedRuntimeLoader.cs').read_text()
from weld_sources import EXPORT_SOURCE
E = EXPORT_SOURCE

class WeldInsertSuccessMessage(unittest.TestCase):
    def test_success_guidance(self):
        self.assertIn(r'string catalogNote = "Select it normally from the editor, either in the Welder category or by typing \"weld\" in the search.";', L)
        self.assertIn('current.Message = "Registered " + info.title + ". " + catalogNote + " ModuleManager patches require a restart.";', L)
        self.assertIn(': weldLiveLoad.Message;', E)

    def test_refresh_failure_still_overrides_guidance(self):
        self.assertIn('current.ReportBug = true;\n                catalogNote = "Catalog refresh failed;', L)
        self.assertIn('!loading && (!inserted || weldLiveLoad.ReportBug)', E)

if __name__ == '__main__': unittest.main()
