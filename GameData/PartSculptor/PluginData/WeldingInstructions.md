# How to Weld Parts

Welding combines multiple connected parts into a single new part. The original vessel is not modified.

In the VAB or SPH, right-click the part you want to use as the reference part and select **Weld parts...**. Read and acknowledge the introductory warning if displayed.

Proceed through the following tabs in order.
____________________________________________________

## 1. Mod Warnings

This tab is only displayed if ReStock or FreeIVA is installed.

* Read the warnings regarding the installed mods.
* It is recommended that you remove both mods and restart KSP before welding.
____________________________________________________

## 2. Part Selection

Select the parts you want to weld together.

* **Select branch** — Select the reference part and its attached descendants.
* **Select all** — Select all eligible connected parts.
* **Clear selection** — Clear the selection except for the reference part.
* Use the individual checkboxes to add or remove parts.

At least two connected parts must be selected.
____________________________________________________

## 3. Weld Options

Configure how the selected parts will be welded.

* Choose whether to use original configuration files or configurations modified by ModuleManager.
* Choose whether to retain or remove functional modules, IVA and crew.
* Choose whether to save the welded part as a subassembly.
* Configure the inclusion of engine plates, decouplers, separators, wheels, landing gear, struts and fuel lines, where applicable.
* Configure inventory capacity and select an EVA hatch if applicable.

Fully extend any landing legs or animated solar panels that you intend to weld in a static position.
____________________________________________________

## 4. Modules

Review the modules associated with the selected parts, including those that will and will not be included in the finished weld.

* Modules with errors are displayed in red.
* Use **Ignore during weld** to exclude unwanted modules.
* Enable **Advanced mode (show modules for each selected part)** to review and exclude individual module instances.
* Use the filter to locate specific modules.
* Use the part checkboxes or the **Show modules for all parts** and **Hide modules for all parts** buttons to control the display.
____________________________________________________

## 5. Warnings

Review the yellow warnings. These describe potential problems, experimental functionality and features that may not be retained.

Select any applicable warnings and click **Deselect toggled parts with yellow warnings** to remove the associated parts from the weld.

Enable **Advanced** to display additional informational warnings.
____________________________________________________

## 6. Errors

Review the red errors and resolve anything preventing the weld.

Correct the relevant settings or select the applicable errors and click **Deselect toggled parts with red warnings** to remove the associated parts.

Return to the previous tabs as necessary.
____________________________________________________

## 7. Fuel Switch Configs

This step is optional.

To configure fuel switching for the welded part:

1. Click **Fuel Switch Configs**.
2. Configure the desired fuel switcher, resources and tank configurations.
3. Click **Save for Welded part**.

If no fuel switching configuration is needed, skip this tab.
____________________________________________________

## 8. Weld

Complete the welding process.

1. Enter a unique part name.
2. Enter the part title that will appear in the editor.
3. Check **I understand the weld warning**, if required.
4. Optionally click **Preview config** to review or edit the generated part configuration.
5. Click **Export welded part**.
6. Review the list of excluded parts, if displayed, and click **Continue welding**.
____________________________________________________

## After Welding

Save your vessel before proceeding.

* **Restart game...** — Recommended method to load the newly welded part, including any applicable ModuleManager patches.
* **Insert part (experimental)** — Load the welded part into the editor without restarting KSP.
* **Insert subassembly (experimental)** — If exporting as a subassembly, use this button to finish saving it before restarting KSP.

The original vessel remains unchanged. Locate the new welded part in the editor and test its functionality before using it in a mission.

 