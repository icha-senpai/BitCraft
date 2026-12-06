# Third-party shims

BitCraft was developed with several paid Unity Asset Store packages. They are not
redistributable, so the public repository ships without them. The folders here let
the project compile and run when a package is absent.

- `FMOD/` is active without `BITCRAFT_FMOD`. The stubs report events as
  invalid, so the game runs silently, but assets keep their FMOD references.
- `OdinInspector/` is active without `ODIN_INSPECTOR`. The stubs have no
  runtime effect, but custom layouts, buttons and editor validation are off.
- `GpuInstancerPrefab*Fallback.cs` is active without `GPU_INSTANCER`. The
  shims preserve the marker, manager, prototype data, and paving handler
  without registering GPU instances. Rendering still uses the built-in
  fallback.
- `MeshCombinerFallback.cs` is active without `BITCRAFT_MESHCOMBINER`. It
  preserves the bake settings without changing any pre-combined meshes.

If you own a package, import it at the version listed in `THIRD-PARTY-NOTICES.md`.
Packages that define their own scripting symbol disable the matching shim on
import.

FMOD for Unity has no scripting define of its own. Set `BITCRAFT_FMOD` after
installing it (Project Settings ▸ Player ▸ Scripting Define Symbols).

The GPU Instancer and Mesh Combiner shims use the original script GUIDs so
existing prefabs and data do not need edits. Before importing either package,
close Unity and move its matching shim scripts and `.meta` files outside
`Assets/` so the installed scripts can take over those GUIDs.
