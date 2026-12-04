# Procedural generator preview and immediate placement

Offline checks do not execute KSP. Test on KSP 1.12.5 with the normal dependencies, both with and without KSPCommunityFixes.

1. In VAB and SPH open Generate procedural part. Select all six shapes. Confirm the shaded 128×128 shape illustration at upper right updates, and the rotatable wireframe is directly below the shape buttons, ahead of dimensions. Change each applicable dimension; the wireframe should update on the next GUI layout while the nominal thumbnail remains stable.
2. Export normally with the opt-in unchecked. Verify the ordinary files and neutral RGB texture. Restart and import the part.
3. In a fresh session with an empty editor, enable Instantiate part in editor after export and use a unique name. Confirm files are saved, one part is registered, and stock root placement works. Repeat on a craft with existing parts and attach the new part using normal editor controls. Check the top, bottom and surface nodes and undo, copy, symmetry, save/reload, launch, and reload after restarting. Confirm no other part database entries disappear.
4. Generate a hollow tube: inspect the open bore, collision wall sections and grey surface in editor and flight. Generate an offset frustum and a rounded box.
5. Preview/edit the config, save an edited title or mass, then export and instantiate. Confirm the disk config and loaded part agree. Stale preview or duplicate name must be rejected. Verify the GUI is responsive and the editor lock releases after completion.
6. Hold an existing part and attempt instantiation. The request must be rejected before exporting. If the loader signature or model registry is incompatible, verify a clear message and intact exported files; restart KSP to use them. Do not use runtime-generated parts for important saves before this acceptance test passes. Runtime compilation bypasses ModuleManager and third-party startup hooks; the restarted version may differ if patches apply.
