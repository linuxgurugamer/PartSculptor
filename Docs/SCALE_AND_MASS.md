# Scale and Mass

PartSculptor scales X, Y, and Z axes and face morphs from baseline values while recalculating mass, cost, resource capacities, and volume readouts without compounding repeated edits[cite: 1].

## Scaling Controls and Directional Stretch Y

* Stretch parts along X, Y, and Z in the PAW, All Controls window, or via the **Stretch** gizmo (red = X, green = Y, blue = Z)[cite: 1].
* **Directional Stretch Y:** The green Y handle points toward the mouse along projected local Y and stretches from that end while holding the opposite axial end fixed until release or cancellation (connected craft may translate along Y to keep joints intact, while symmetry counterparts use normal scaling and attachment behavior)[cite: 1].
* **Lock proportions** links X, Y, and Z uniformly; **Lock X/Z** links X and Z while leaving Y unchanged (preserving existing X/Z ratios)[cite: 1].

## Career Mode Limits

In **Career Mode**, per-axis and total volume (`X × Y × Z`) limits depend on the VAB or SPH upgrade level[cite: 1]:

| Facility level | Minimum per axis | Maximum per axis | Volume limit (X × Y × Z) |
| --- | ---: | ---: | ---: |
| 1 | 0.75x | 1.5x | 3x[cite: 1] |
| 2 | 0.5x | 3x | 27x[cite: 1] |
| 3+ | 0.25x | 10x | 1,000x[cite: 1] |

Both per-axis and volume caps apply simultaneously (for example, `1.5x` on all three axes at level 1 exceeds the `3x` volume limit)[cite: 1]. Science and Sandbox modes ignore Career limits, saved craft are not resized on load even if above current limits, and Career limits can be adjusted or disabled in `Settings.cfg` while general mass and volume safety caps remain active[cite: 1].

## Mass, Cost, Resources, and Part Volume

* **Non-compounding scaling:** Dry mass, cost, and resource capacities scale from original baseline values so repeated edits never compound, and fuel fill levels are preserved as capacities change[cite: 1].
* **Part volume readout:** Shown in the editor and flight PAW in cubic metres (`m³`) for the currently rendered, deformed model by integrating closed mesh surfaces (welding coincident seam vertices) and subtracting enclosed inner shells, refreshing while the PAW is open[cite: 1].
  * Open, non-manifold, unreadable, or skinned surfaces lack a solid volume (partial readings are marked; no closed shell reports `Unavailable`)[cite: 1].
  * Multiple shells are marked approximate (overlapping solids are not Boolean-unioned, and nested shells alternate material and void; models without an interior, such as exterior-only fuel tanks, only reflect modeled surfaces)[cite: 1].
  * This readout is independent of existing resource, mass, and cost scaling multipliers[cite: 1].