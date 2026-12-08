# Weld title manual acceptance checks

- Open Weld parts; the title is prefilled with the reference part's displayed title.
- Set a valid unique internal name, select two parts, acknowledge the warning. Clear the title or enter only spaces: both Preview and Export are disabled and the error is red.
- Enter `GURU Tank 2.5m (Mk II) — 日本語!` and preview/export in both config source modes. The title should be unchanged, and the name and model path independent of it.
- Enter `Test {A}=B // # <tag> \\`; preview/export must contain a safe title value and URL-safe encodedPartTitle in the Welded module. Restart and verify the exact title in the loaded part and the manager (stock UI may interpret rich text or lack glyphs).
- Save preview edits, return to the welding window, change the title: stale edits must be reviewed again. Preview may not override the title or its encoding; edit the title in the welding window.
- Verify existing welded parts without encodedPartTitle still load and list as before, including the GURU description link.
