# Changelog

All notable changes to **SolidSprite** (`com.bluecogwheel.solidsprite`) are documented in this file.

## [1.0.0] - 2026-12-07

### Added
- **Bit-Parallel Dual-Axis Greedy Mesher**: Watertight 3D extrusion from standalone PNGs, `Multiple`-mode spritesheets, `SpriteAtlas` entries, and PSD/PSB sprites.
- **Smooth Contours & Relief Profiles**: Marching Squares + Ramer-Douglas-Peucker contour smoothing, `Flat`, `Beveled`, and `Inflated` (C2 quintic dome) profiles, Taubin smoothing, stem-safe despeckling, micro-island pruning, and alpha-bleed dilation.
- **UV & Atlas Accuracy**: Half-texel OPC UV clamping (`Point` / `Bilinear`) and 2D affine `SpriteAtlas` isolation.
- **Unity 6 URP 17 Shaders**: SRP-Batcher-compatible `SolidSprite/URP/Lit` and `SolidSprite/URP/Unlit` shaders with silhouette shadow casting, flip-safe normals, `_RimTint` side darkening, and optional split side submesh & `BackSprite`.
- **Editor Workflow**: Live Scene-view preview, 1-click **Bake Mesh & Prefab** (static `.asset` + `.prefab` with optional auto-collider), **SolidSprite Studio** window, Scene drag-and-drop overlay, batch baking, and inline asset diagnostics.
- **Runtime API**: Public `SolidSpriteRuntimeBuilder.BuildMesh` API for dynamic runtime generation.
- **Open-Source Release**: Published under **MPL-2.0** (`com.bluecogwheel.solidsprite`) with **CC0-1.0** Quickstart and HD-2D sample scenes.
