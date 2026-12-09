<p align="center">
  <img src="docs/media/solidsprite_logo.png" alt="SolidSprite logo" width="112" />
</p>

<h1 align="center">SolidSprite</h1>

<p align="center">
  <strong>Turnkey CPU-only 2D sprite to greedy-meshed 3D cutout generator for Unity 6 URP 17+.</strong>
</p>

<p align="center">
  <a href="https://openupm.com/packages/com.bluecogwheel.solidsprite/"><img src="https://img.shields.io/npm/v/com.bluecogwheel.solidsprite?label=openupm&amp;registry_uri=https://package.openupm.com&amp;color=38BDF8" alt="OpenUPM" /></a>
  <a href="https://github.com/BlueCogwheel/solidsprite/releases"><img src="https://img.shields.io/github/v/release/BlueCogwheel/solidsprite?color=0EA5E9" alt="GitHub Release" /></a>
  <a href="LICENSE.md"><img src="https://img.shields.io/badge/license-MPL--2.0-blue" alt="MPL-2.0 License" /></a>
  <img src="https://img.shields.io/badge/Unity-6000.0%2B%20(URP%2017%2B)-0F172A" alt="Unity 6000.0+ URP 17+" />
</p>

<p align="center">
  <a href="README_JA.md">日本語ドキュメント (Japanese)</a> ·
  <a href="https://github.com/BlueCogwheel/solidsprite/releases">Releases</a> ·
  <a href="LICENSE.md">MPL-2.0 License</a> ·
  <a href="TRADEMARK.md">Brand Policy</a>
</p>

---

![SolidSprite Hero Comparison](docs/media/hero_split.png)

SolidSprite turns standalone PNGs, `Multiple`-mode sliced spritesheets, `SpriteAtlas` entries, and layered PSD/PSB sprites into lean, watertight 3D cutout meshes with SRP-Batcher-compatible Unity 6 URP 17 materials—baked in one click to static `.asset` meshes and `.prefab`s, or built dynamically via C# at runtime.

| Drag-Drop & Live Shadows | Bevel / Inflate & BackSprite | Greedy Mesh & Atlas UV Isolation |
| :---: | :---: | :---: |
| ![Drag and drop into Scene](docs/media/dragdrop_shadow.gif) | ![Curved relief and back sprite](docs/media/relief_backsprite.gif) | ![Wireframe and atlas UV clamping](docs/media/atlas_wireframe.gif) |

## Key Features

- **Bit-Parallel Dual-Axis Greedy Mesher**: Produces clean, watertight 3D hulls with T-junction stitching and Earcut triangulation—dramatically fewer triangles than naive voxel extrusions.
- **Smooth Contours & Curved Relief**: Marching Squares + Ramer-Douglas-Peucker contour smoothing, stem-safe alpha despeckling, micro-island pruning, alpha-bleed dilation, and `Flat`, `Beveled`, or `Inflated` (C2 quintic dome) profiles with Taubin smoothing.
- **Pixel-Exact UV & Atlas Safety**: Local-space half-texel OPC UV clamping (`Point` or `Bilinear`) and 2D affine `SpriteAtlas` isolation prevent bleeding from neighboring sprites.
- **Unity 6 URP 17 Shaders**: Bundled `SolidSprite/URP/Lit` and `SolidSprite/URP/Unlit` shaders share a single `UnityPerMaterial` CBUFFER (SRP Batcher compatible) with silhouette shadow casting, 180° flip-safe normals, `_RimTint` side darkening, and optional split side submesh & `BackSprite`.
- **1-Click Editor & Runtime API**: Live Scene-view preview, **SolidSprite Studio** window, Scene drag-and-drop overlay, batch baking, auto-collider generation, and `SolidSpriteRuntimeBuilder.BuildMesh(...)` for runtime use.

![SolidSprite Studio UI](docs/media/studio_ui.png)

## Requirements

- **Unity 6000.0+** (3D Universal Render Pipeline **URP 17.0+**)
- **.NET 8 SDK** *(optional — only needed to run the 151 headless core unit tests & CLI smoke checks)*

> **Scope Note**: Targets Unity 6+ URP 3D only. Built-in Render Pipeline and HDRP shaders are not bundled, and multi-frame flipbook/Aseprite animation baking is out of scope for v1.0.0.

## Installation

Choose any of the four methods below:

### 1. OpenUPM (Recommended)
```sh
openupm add com.bluecogwheel.solidsprite
```

### 2. Unity Package Manager (Git URL)
In Unity: `Window > Package Manager > + > Add package from git URL...`
```text
https://github.com/BlueCogwheel/solidsprite.git?path=/Packages/com.bluecogwheel.solidsprite
```

### 3. UPM Tarball (`.tgz`)
Download `com.bluecogwheel.solidsprite-1.0.0.tgz` from [Releases](https://github.com/BlueCogwheel/solidsprite/releases), then use `Window > Package Manager > + > Add package from tarball...`.

### 4. Classic `.unitypackage`
Download `SolidSprite_v1.0.0.unitypackage` from [Releases](https://github.com/BlueCogwheel/solidsprite/releases), then use `Assets > Import Package > Custom Package...`.

## Quickstart

1. Open **GameObject > 3D Object > SolidSprite** (or **Window > SolidSprite > Studio**, or drag a `.png` / `.psb` straight into the Scene view).
2. Assign any 2D `Sprite` in **Source Sprite** (source textures must have **Read/Write Enabled** in Texture Import Settings; the Inspector offers a 1-click fix).
3. Pick a **Style Preset** (`Pixel Voxel`, `Tabletop Standee`, `Smooth Cutout`) or tune **Extrusion Depth**, **Alpha Cutoff**, **Profile**, **Filter Mode**, and **Rim Tint**.
4. Click **Bake Mesh & Prefab** to export a static `.asset` Mesh and `.prefab` with zero runtime meshing cost.

## License & Commercial Game FAQ

| Component | License | Summary |
| :--- | :--- | :--- |
| C# Code & URP Shaders | **[MPL-2.0](LICENSE.md)** | Open-source file-level copyleft |
| Quickstart & HD-2D Samples | **CC0-1.0** | Public domain waiver ([Third-Party Notices](Packages/com.bluecogwheel.solidsprite/Third-Party%20Notices.txt)) |
| `BlueCogwheel` Name & Logo | **All Rights Reserved** | Protected publisher brand ([TRADEMARK.md](TRADEMARK.md)) |

### Can I use SolidSprite in commercial, indie, mobile, or console games (`IL2CPP`)?
**Yes — 100% free, zero royalties, zero game-source disclosure.** Under MPL-2.0 (§3.3 *Larger Work*), compiling SolidSprite's runtime C# and shaders into your commercial game or shipping baked `.asset` meshes and `.prefab`s does **not** require releasing your game's source code.

### Do I need to credit BlueCogwheel or SolidSprite in my game?
No attribution is required for shipped games or baked meshes (crediting *SolidSprite by BlueCogwheel* is appreciated, never mandatory).

### What if someone redistributes or resells SolidSprite itself?
Anyone redistributing or reselling SolidSprite (modified or unmodified) **must** preserve BlueCogwheel's copyright and MPL-2.0 notices, disclose that the code is open-source under MPL-2.0, publish the source code of any modified SolidSprite files, and remove all **BlueCogwheel** branding/logos per [TRADEMARK.md](TRADEMARK.md).

## Solo Maintenance & Support

SolidSprite is maintained as a **solo open-source showcase** on a best-effort, "as-is" basis for **Unity 6000.0+ (URP 17+)**.

- **Bug Reports & Feedback**: Open an issue using the [Issue Templates](.github/ISSUE_TEMPLATE/bug_report.yml).
- **External Pull Requests**: Closed by default (see [CONTRIBUTING.md](CONTRIBUTING.md)).
- **Security**: See [SECURITY.md](SECURITY.md) for private vulnerability reporting.
- **Contact**: `bluecogwheel@gmail.com`

---

<p align="center">
  <a href="https://github.com/BlueCogwheel">
    <img src="docs/media/bluecogwheel_banner_light.png#gh-light-mode-only" alt="Maintained by BlueCogwheel" width="220" />
    <img src="docs/media/bluecogwheel_banner_dark.png#gh-dark-mode-only" alt="Maintained by BlueCogwheel" width="220" />
  </a>
</p>
