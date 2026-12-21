"""Check the full version so a new patch can restart at build zero."""
import json


def check_release(test, root, minimum):
    versions = [json.loads((root / path).read_text())['VERSION']
                for path in ('PartSculptor.version', 'GameData/PartSculptor/PartSculptor.version')]
    test.assertEqual(*versions)
    numbers = tuple(versions[0][key] for key in ('MAJOR', 'MINOR', 'PATCH', 'BUILD'))
    test.assertGreaterEqual(numbers, minimum)
    expected = '.'.join(map(str, numbers))
    assembly = (root / 'PartSculptor/AssemblyVersion.cs').read_text()
    for attr in ('AssemblyVersion', 'AssemblyFileVersion'):
        test.assertIn(f'{attr}("{expected}")', assembly)
    for path in ('Version.md', 'GameData/PartSculptor/Version.md'):
        test.assertEqual((root / path).read_text().strip(), expected)
