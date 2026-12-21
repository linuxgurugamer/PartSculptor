"""Verify the unified rules format and source integration, independent of KSP."""
from pathlib import Path
import unittest
from weld_sources import ROOT, method

GAME = ROOT.parent / 'GameData/PartSculptor'
LOADER = (ROOT / 'PartSculptorRuleConfig.cs').read_text()
LOCKS = (ROOT / 'PartSculptorWhiteBlacklist.cs').read_text()
RULES = (ROOT / 'Welding/WeldRules.cs').read_text()

def parse_nodes(text):
    """Subset of ConfigNode syntax used in the shipped rules: flat values in nested nodes."""
    stack, roots, pending = [], [], None
    for raw in text.splitlines():
        line = raw.split('//', 1)[0].strip()
        if not line:
            continue
        if line == '{':
            assert pending is not None
            node = (pending, [], [])
            (stack[-1][2] if stack else roots).append(node)
            stack.append(node)
            pending = None
        elif line == '}':
            assert pending is None and stack
            stack.pop()
        elif '=' in line:
            assert stack and pending is None
            stack[-1][1].append(tuple(x.strip() for x in line.split('=', 1)))
        else:
            assert pending is None
            pending = line
    assert not stack and pending is None
    return roots

class UnifiedRules753(unittest.TestCase):
    def test_single_root_and_direct_children(self):
        roots = parse_nodes((GAME / 'Rules.cfg').read_text())
        self.assertEqual(len(roots), 1)
        root, values, children = roots[0]
        self.assertEqual(root, 'PARTSCULPTOR')
        self.assertEqual(values, [])
        self.assertEqual([n[0] for n in children], ['LOCKS'] + ['WELD_RULES'] * 111)
        self.assertTrue(all(not n[2] for n in children))
        self.assertEqual(children[0][1], [])  # shipped example locks remain inactive
        for _, fields, _ in children[1:]:
            self.assertEqual(sum(k in ('module', 'modulePattern', 'baseClass', 'namespace',
                                       'path', 'partName', 'partNamePattern', 'partClass', 'partConfig')
                                 for k, v in fields), 1)
            self.assertEqual(sum(k == 'action' for k, v in fields), 1)

    def test_old_files_not_shipped_and_settings_separate(self):
        self.assertFalse((GAME / 'PartSculptorLocks.cfg').exists())
        self.assertFalse((GAME / 'WeldRules.cfg').exists())
        self.assertTrue((GAME / 'WeldSettings.cfg').is_file())

    def test_shared_loader_uses_every_root_and_every_direct_child(self):
        self.assertIn('foreach (ConfigNode root in GameDatabase.Instance.GetConfigNodes("PARTSCULPTOR"))', LOADER)
        self.assertIn('foreach (ConfigNode node in root.GetNodes(childName))', LOADER)
        self.assertIn('yield return node;', LOADER)
        self.assertIn('<Compile Include="PartSculptorRuleConfig.cs" />', (ROOT / 'PartSculptor.csproj').read_text())
        for code, child in [(LOCKS, 'LOCKS'), (RULES, 'WELD_RULES')]:
            load = method(code, 'static void Load(')
            self.assertLess(load.index('IsReady()'), load.index(f'PartSculptorRuleConfig.Nodes("{child}")'))
            self.assertIn('loaded = true;', load)

    def test_only_nested_format_and_existing_precedence(self):
        for source in (LOADER, LOCKS, RULES):
            self.assertNotIn('PARTSCULPTOR_LOCKS', source)
            self.assertNotIn('PARTSCULPTOR_WELD_RULE', source)
        self.assertEqual(LOADER.count('GetConfigNodes('), 1)
        self.assertIn('rules[rule.Module] = rule;', RULES)
        self.assertIn('patterns.RemoveAll(r => r.SameSelector(rule))', RULES)
        self.assertIn('locks[key].Add(name)', LOCKS)
        self.assertIn('ignoredModules.Add(name)', LOCKS)

if __name__ == '__main__':
    unittest.main()
