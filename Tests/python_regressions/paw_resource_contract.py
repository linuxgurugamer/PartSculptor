"""Source-contract helpers for the stock PAW refresh regression checks.

These tests inspect production C#; they cannot execute KSP/Unity UI callbacks.
"""
from pathlib import Path
import re

ROOT = Path(__file__).resolve().parents[2]
SOURCE = (ROOT / 'PartSculptor/PartSculptor.cs').read_text(encoding='utf-8-sig').split('public partial class ModulePartSculptor', 1)[1]


def method(signature):
    """Extract a module-level method, using the source's indentation convention."""
    match = re.search(r'^        ' + re.escape(signature) +
                      r'[^{}]*?\n        \{\n(.*?)^        \}', SOURCE,
                      flags=re.MULTILINE | re.DOTALL)
    if not match:
        raise AssertionError('Missing module method: ' + signature)
    return match.group(1)


def assert_display_only(test, body):
    """No resource writes, transfers, slider callbacks or scaling in UI refresh."""
    test.assertNotRegex(body, r'\b(?:amount|maxAmount)\s*(?:[+*/-]?=(?!=)|\+\+|--)')
    test.assertNotRegex(body, r'\b(?:ApplyResourceScaling|RequestResource|TransferResource|SendEvent|SetValueWithoutNotify|UpdateVolume)\s*\(')
    test.assertNotRegex(body, r'\b(?:progBar|slider)\s*\.')
