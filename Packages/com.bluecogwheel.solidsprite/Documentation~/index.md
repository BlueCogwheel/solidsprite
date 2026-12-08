# SolidSprite Documentation

SolidSprite converts 2D Unity sprites (standalone PNGs, Multiple-mode spritesheets, SpriteAtlas packs, and layered PSD/PSB sprites) into watertight, greedy-meshed 3D cutout meshes with Unity 6 URP 17+ Lit and Unlit materials.

## Requirements

- Unity 6000.0 or newer
- Universal Render Pipeline (URP) 17.0 or newer

## Installation

1. Import `SolidSprite_v1.0.0.unitypackage` via `Assets > Import Package > Custom Package...`, OR
2. Open `Window > Package Manager`, click `+` > `Add package from tarball...`, and select `com.bluecogwheel.solidsprite-1.0.0.tgz` (or `Add package from git URL...` → `https://github.com/BlueCogwheel/solidsprite.git?path=/Packages/com.bluecogwheel.solidsprite`).

## Workflow

1. Select a Sprite in the Project window and use `Assets > SolidSprite > Create 3D Cutout in Scene` or drag a Sprite onto `SolidSpriteAuthoring`.
2. Tune extrusion depth, alpha cutoff, edge profile (`Flat`, `Beveled`, `Inflated`), UV filter mode, or optional `BackSprite` and `Split Side Submesh` in the Inspector or `Window > SolidSprite > Studio`.
3. Click **Bake Mesh & Prefab** to write static `.asset` and `.prefab` files with zero runtime meshing overhead.

## Runtime API

Call `SolidSpriteRuntimeBuilder.BuildMesh(sprite, options, backSprite)` when dynamic runtime mesh generation is required. Source textures must have Read/Write enabled in the Texture Importer.

## Support & License

- **Publisher**: BlueCogwheel (`bluecogwheel@gmail.com`)
- **Repository & Issue Tracker**: https://github.com/BlueCogwheel/solidsprite
- **License**: See `LICENSE.md` and `Third-Party Notices.txt` in the package root.
