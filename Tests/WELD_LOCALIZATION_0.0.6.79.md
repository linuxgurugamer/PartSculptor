# 0.0.6.79 acceptance checks (in KSP)

- Weld two parts whose external attachment IDs are both `bottom`; verify `bodyLiftOnlyAttachName` and nested `attachNodeName` refer to the exported node belonging to the correct source. Review references to internal nodes removed by welding.
- Export a morphed part, a weld, and a procedural part. Each folder must contain `part.cfg`, `model.mu`, and `Localization.cfg`, with unique title and description keys matching the PART. Verify that edited preview descriptions are saved and that weld report comments survive.
- Enter a welded title containing punctuation and Unicode, and verify the exact title in the manager before restart and in the editor after restart. Check that the description has the corrected wording, literal issue URL and complete disclaimer. Verify the newly generated procedural part displays its text immediately and after restart.
- Verify all exports use `organizerSubcategory = morphed` with and without VABOrganizer installed, and that editing the preview cannot assign another subcategory.
