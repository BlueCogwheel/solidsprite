<p align="center">
  <img src="https://raw.githubusercontent.com/BlueCogwheel/solidsprite/main/docs/media/solidsprite_logo.png" alt="SolidSprite logo" width="96" />
</p>

# SolidSprite — 2D Sprite to Solid 3D Cutout Mesher for Unity URP

SolidSprite converts standalone PNGs, `Multiple`-mode sliced spritesheets, `SpriteAtlas` entries, and PSD-imported sprites into lean, watertight 3D cutout meshes with turnkey Unity 6 (URP 17) SRP-Batcher-compatible materials.

## Quickstart

1. Install `com.bluecogwheel.solidsprite` via OpenUPM (`openupm add com.bluecogwheel.solidsprite`), UPM Git URL (`https://github.com/BlueCogwheel/solidsprite.git?path=/Packages/com.bluecogwheel.solidsprite`), tarball (`.tgz`), or `.unitypackage`.
2. Click **GameObject → 3D Object → SolidSprite** (or open **Window → SolidSprite → Studio**, or drop a PNG straight onto the Scene view).
3. Assign any 2D `Sprite` in the **Source Sprite** slot (or use **Browse...** / drag-drop a `.png` or `.psb` file) to inspect the live 3D extruded preview in the Scene view.
4. Pick a **Style Preset** (`Pixel Voxel`, `Tabletop Standee`, `Smooth Cutout`, or `Reset`), or fine-tune **Extrusion Depth**, **Alpha Cutoff**, **Pivot Alignment**, **Smooth Contours**, **Filter Mode** (`Point` or `Bilinear`), **Rim Tint**, and optional **Split Side Submesh** in the Inspector.
5. Click **Bake Mesh & Prefab** (or use **Tools > SolidSprite > Bake Selected** for batch baking) to export a static `.asset` Mesh and `.prefab` with full Undo support.

## Bundled URP Materials & Warnings

- **Materials/SolidSprite-URPLit.mat**: Opaque PBR lit material with silhouette shadow casting, 180-degree flip-safe normals, and `_RimTint` side darkening.
- **Materials/SolidSprite-URPUnlit.mat**: Lightweight unlit material sharing the same `UnityPerMaterial` CBUFFER layout.
- **Inline Inspector Warnings**:
  - **Enable Read/Write on Asset**: 1-click fix when an unreadable PSD/PSB texture cannot be decoded from PNG/JPG bytes.
  - **Mipmap Gutter Warning**: Alerts when mipmaps are enabled on a tight spritesheet with `< 2px` gutter.
  - **Semi-Transparent Fringe Notice**: Alerts when `> 5%` of pixels are semi-transparent (`0.05 < alpha < 0.95`).

## License & Support

- **License**: **MPL-2.0** for C# code & shaders (`LICENSE.md`); **CC0-1.0** for bundled samples (`Third-Party Notices.txt`); `BlueCogwheel` branding reserved (`TRADEMARK.md`). Shipped games & baked assets owe zero royalties and zero game-source disclosure.
- **Repository & Issue Tracker**: https://github.com/BlueCogwheel/solidsprite
- **Email**: `bluecogwheel@gmail.com`
