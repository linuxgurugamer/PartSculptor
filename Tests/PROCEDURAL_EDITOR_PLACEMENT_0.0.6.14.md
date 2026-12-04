# Manual acceptance: generated part database directory

1. Start KSP with no GeneratedParts directory (use a clean test installation; do not delete backing assets used by existing craft). Open the generator and instantiate a uniquely named part. Verify there is no Path.Combine(path1) exception and that a grey part is available for placement.
2. Instantiate a second unique part in the same session to exercise reuse of the registered parent folders. Repeat after restarting KSP to exercise an already scanned GeneratedParts folder.
3. Verify model and config URLs match PartSculptor/GeneratedParts/<name>/model and /part, with physical paths under the actual GameData directory. Enable debugLogChanges and check `Generated editor directory:` if debugging is needed.
4. Repeat with an existing craft and in an empty editor; save and reload both. Check that ordinary explicit export is unaffected.
5. If registration fails after saving, verify backing files remain on disk, editor locks are released and the part loads normally after restart. Use a different unused name for a new test rather than deleting parts used by a vessel.

These are in-game checks; Python source contracts do not execute KSP's UrlDir or PartLoader.
