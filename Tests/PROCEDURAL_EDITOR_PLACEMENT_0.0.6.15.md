# Manual acceptance: physical generated directory registration

1. Restart KSP with 0.0.6.15 and use a new unique generated part name. Do not delete backing assets used by saved vessels.
2. Instantiate with a previously absent GeneratedParts folder in a test installation, then instantiate a second unique part to test existing database directory reuse.
3. Repeat with a preexisting GeneratedParts directory after restarting KSP. Verify the new part has exactly one database model and PART config entry.
4. Test on Windows with the application root containing KSP_x64_Data/../ and mixed path separators. Confirm model and config URLs use forward slashes and the actual saved part directory.
5. If registration fails, capture the full Unexpected GameDatabase directory message (actual and expected identities, parentMatches, urlMatches, pathMatches). With debugLogChanges enabled, look for Generated editor directory segment.
6. Place the grey part, save and reload the craft, then restart KSP and reload again. Verify ordinary Export remains unaffected.

These checks require the game runtime; the Python tests only verify source contracts.
