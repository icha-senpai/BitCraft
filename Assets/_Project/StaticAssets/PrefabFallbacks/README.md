# Prefab fallbacks

These assets use art already in the repository. They do not require the original
vendor packages or files from a Steam install.

- The legacy raft and rowboat use `boat_raft.fbx` and `bitcraft_canoe.fbx`.
  The legacy sailing vessels reuse geometry and materials from Sailboat and
  CargoShip, scaled to fit each prefab. They approximate the missing models.
- The lamp glow, fountain splash, canoe ripples, and boat water mask retain the
  missing assets' GUIDs (and referenced nested prefab IDs), so existing
  scene placements and prefab overrides still apply.
- `BoatWaterMask` and the fallback water shader share stencil bit `8`. This is
  a visual-only mask; it does not change water depth or collision.
