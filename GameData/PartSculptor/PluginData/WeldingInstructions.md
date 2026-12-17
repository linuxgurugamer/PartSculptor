# How to Weld Parts

Welding combines multiple connected parts into a single new part. The original vessel is not modified.

In the VAB or SPH, right-click the part you want to use as the reference part and select **Weld parts...**. Read and acknowledge the introductory warning if displayed.

Use **?** in the upper left to open these instructions. Click **?** again to return to your previous tab. If the button is hidden, clear **Hide welding help button** in Settings and reopen the welding window.

The bottom bar shows included parts out of all connected parts, final module definitions, errors and warnings. A dash means the final module count is unavailable. Enable **Advanced** on Warnings to see hidden notices. If the bar says **Confirm Warning**, review the warnings and acknowledge them on Weld.

## 1. Part Selection

Select the parts you want to weld together.

- **Select branch** — Select the reference part and its attached descendants.
- **Select all** — Select all eligible connected parts.
- **Clear selection** — Clear the selection except for the reference part.
- Use the individual checkboxes to add or remove parts.

At least two connected parts must be selected.

The fixed reference is cyan. Other parts included in the weld are green while Part Selection is open. **Appearance only** marks parts whose primary function will be removed. Check **Excluded parts** below the list for reasons, including branches removed by Weld Settings.

## 2. Mod Warnings

This tab is only displayed if ReStock or FreeIVA is installed.

- Read the warnings regarding the installed mods.
- It is recommended that you remove both mods and restart KSP before welding.

## 3. Weld Settings

Click a heading to expand or collapse it. Use **Expand all** or **Collapse all** to change the whole page. Sections appear when they apply to your craft.

- **General settings** — Enter a unique part name and display title. Choose the config source and whether to save as a subassembly.
- **Functional modules** — Choose one of three modes. Retain functionality or make a static snapshot with or without crew and IVA. Expand **Module list** to inspect individual definitions.
- **Crew, IVA and hatches** — Choose one interior or remove the IVA while keeping seats. Select a hatch when prompted.
- **Inventory** — Use the largest inventory, merge capacities or remove inventory. Stored items are never copied.
- **Solar panels** — Extend animated panels before converting them to fixed panels. Review estimated generation and excluded panels.
- **Special parts and static geometry** — Check which parts will lose functionality or disconnect. Extend landing legs first. Choose whether to keep struts and fuel lines for appearance.
- **Fuel Switch Configurator** — Review the current setup. Use **Refresh current configuration** to recalculate it. Click **Open Fuel Switch Configurator**, edit resources and switchers, then click **Save for Welded part**. Recheck the setup after changing the weld.
- **Advanced settings** — Review bindings, choose export comments and enable diagnostics as needed. RCS flight logging applies to newly exported welds.

### Module list

Review the modules associated with the selected parts, including those that will and will not be included in the finished weld.

- Modules with errors are displayed in red.
- Set **Ignore during weld** to **Yes** to exclude a module type across all parts. In Advanced mode, use the same switch to exclude one instance. Set it back to **No** to restore it.
- Enable **Advanced mode (show modules for each selected part)** to review and exclude individual module instances.
- Use the filter to locate specific modules.
- Use the part checkboxes or the **Show modules for all parts** and **Hide modules for all parts** buttons to control the display.

## 4. Warnings

Review the yellow warnings. These describe potential problems, experimental functionality and features that may not be retained.

Select any applicable warnings and click **Deselect toggled parts with yellow warnings** to remove the associated parts from the weld.

Enable **Advanced** to display additional informational warnings.

## 5. Errors

Review the red errors. To omit a failing module, set **Ignore during weld** to **Yes** under **Weld Settings** → **Functional modules** → **Module list**. If another module needs it, restore it or exclude the dependent module too.

Correct the relevant settings or select the applicable errors and click **Deselect toggled parts with red warnings** to remove the associated parts.

Click a warning or error message to open the relevant controls.

## 6. Weld

Complete the welding process.

1. Check **I understand the weld warning**, if required.
2. Optionally click **Preview config** to review or edit the generated part configuration.
3. Click **Export welded part**.
4. Review the list of excluded parts, if displayed, and click **Continue welding**.

## After Welding

Save your vessel before proceeding.

- **Restart game...** — Recommended method to load the newly welded part, including any applicable ModuleManager patches.
- **Insert part (experimental)** — Load the welded part into the editor without restarting KSP.
- **Insert subassembly (experimental)** — If exporting as a subassembly, use this button to finish saving it before restarting KSP.

The original vessel remains unchanged. Locate the new welded part in the editor and test its functionality before using it in a mission.
