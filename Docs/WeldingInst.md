# **How to Weld Parts**

Welding is the process of combining a number of joined parts into a single new part. The original vessel is not in any way altered.

In the VAB or SPH, right click on the part you want to use as your reference part and select Weld parts.... If the initial warning appears simply read it and accept it.

Proceed through the tabs below in order.

## **1. Mod Warnings**

This tab will only be displayed if ReStock or FreeIVA is installed.

- Read the warnings about the installed mods.
- Remove both mods and restart KSP before you weld.

## **2. Part Selection**

Select the parts you wish to weld together.

- Select branch — select the reference part and all its attached descendants.
- Select all — select all eligible connected parts.
- Clear selection (apart from the reference section)
- Use the individual checkboxes to either add or remove parts.

At least two connected parts must be selected.

## **3. Weld Options**

Configure how the selected parts will be welded.

- Whether to use the original config files or the config files modified by ModuleManager.
- Decide whether to keep or remove the functional modules, IVA and crew.
- Decide whether to save the welded part as a sub-assembly.
- Set up the inclusion of engine plates, decouplers, separators, wheels, landing gear, struts and fuel lines as appropriate.
- Set inventory capacity and select an EVA hatch if required.

Fully extend any landing legs or animated solar panels that you plan to weld in a static position.

## **4. Modules**

Look at the modules associated with the selected components, both those that will be in the finished weld and those that won't.

- Any modules with errors are shown in red.
- Use 'Ignore during weld' to exclude unwanted modules.
- Tick 'Advanced mode (show modules for each selected part)' to enable viewing of and the ability to exclude individual module instances.
- Use the filter to find the modules you're looking for.
- Use the part checkboxes or the 'Show modules for all parts' and 'Hide modules for all parts' buttons to control the display.

## **5. Warnings**

Review the yellow warnings. These detail potential issues, experimental functionality and features which may or may not be retained.

Select any applicable warnings and then click 'Deselect toggled parts with yellow warnings' to remove the associated parts from the weld.

Enable 'Advanced' to show the extra informational warnings.

## **6. Errors**

Review the red errors and deal with anything which is stopping the weld.

Correct the relevant settings or select the appropriate errors and then click **Deselect toggled parts with red warnings** to remove the associated parts.

Return to the previous tabs as necessary.

## **7. Fuel Switch Configs**

This step is optional.

To configure fuel switching for the welded part:

1. Click Fuel Switch Configs
2. Set up the required fuel switcher, resources and tank configuration.
3. Click Save for Welded part.

If you don't require any fuel switching configuration then just skip this tab.

## **8. Weld**

Complete the welding process.

1. Enter a unique part name.
2. Enter the part title that will appear in the editor.
3. Check I understand the weld warning (if required).
4. Optionally click 'Preview config' to review or edit the generated part configuration.
5. Click Export welded part.
6. Check the list of excluded parts (if one is displayed) and click Continue welding.

## **After Welding**

Save the vessel first.

- Restart game... (Recommended way of loading the newly welded part in with any applicable ModuleManager patches)
- **Insert part (experimental)** — load the welded part into the editor without having to restart KSP.
- Insert subassembly (experimental) — if you're exporting as a subassembly use this button to finish saving it prior to re-starting KSP.

The original vessel remains unchanged. Locate the new welded part in the editor and test its functionality before using it in a mission.
