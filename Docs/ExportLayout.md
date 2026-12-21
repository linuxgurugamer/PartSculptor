# Export and welding source map

All paths below are relative to the directory containing PartSculptor.csproj. The C# namespace remains `PartSculptor`.

| Directory | Responsibility | Start here |
| --- | --- | --- |
| Export/ | Configuration loading, names, paths, localization, shared validation and preview controls | PartConfigLoader.cs, PartExportPaths.cs, PartExportValidator.cs, ExportConfigPreview.cs |
| Export/Morphed/ | Single-part export, policy, preview and validation | MorphedPartExportWindow.cs, MorphedPartExporter.cs |
| Welding/ | Session, source data, rules, plan stages, validation, report and output | WeldSession.cs, WeldPlanBuilder.cs, WeldPlanValidator.cs, WeldedPartExporter.cs |
| Welding/UI/ | Editor controls, window state, selection and management of saved parts | WeldedPartExportWindow.cs, WeldWindowState.cs, WeldPartSelector.cs, WeldedPartsWindow.cs |
| Welding/Processing/ | Source preparation, processing, configuration assembly and export confirmation | WeldSourcePreparation.cs, WeldModuleProcessor.cs, WeldConfigWriter.cs, WeldExportFlow.cs |
| Welding/Runtime/ | Loading exported parts, editor category, control surface and engine integration | WeldedRuntimeLoader.cs, KBFilter.cs |
| MuWriter/ | Binary model serialization for single, generated and welded parts | StaticMuWriter.cs and its partial files |

## Finding existing code

The former top-level WeldSession.cs and WeldPlan.cs are now WeldWindowState.cs and WeldSourcePreparation.cs. The original data classes keep their names under Welding/. WeldWindow.cs became WeldedPartExportWindow.cs. WeldExporter.cs became WeldExportFlow.cs. Its FinishWeldExport method checks the reviewed plan against a fresh build before calling WeldedPartExporter.Export.

The old WendedPartCategoryAddon.cs contained an inactive category implementation and an active KBFilter class. The active class is now in KBFilter.cs. Docs/Archive preserves the inactive implementation and the previously uncompiled LegacyEngineFXConverter as text.

## Maintaining the project

Keep the explicit Compile entries in PartSculptor.csproj synchronized with source paths. Preserve their order when relocating partial classes. Update the linked production files in Tests/RegressionRunner and the source locations in Tests/python_regressions/weld_sources.py when moving files. Run `python -B Tests/run_regressions.py` from the solution directory. See Tests/WeldPlanWindows.md for KSP checks.
