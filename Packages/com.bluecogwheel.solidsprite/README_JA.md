<p align="center">
  <img src="https://raw.githubusercontent.com/BlueCogwheel/solidsprite/main/docs/media/solidsprite_logo.png" alt="SolidSprite logo" width="96" />
</p>

# SolidSprite — Unity URP向け 2Dスプライト立体化メッシャー

SolidSpriteは、単体PNG、`Multiple`モードのスプライトシート、`SpriteAtlas`、PSDスプライトから、水密で軽量な3D切り出しメッシュを生成し、Unity 6 (URP 17) 対応のSRP Batcher互換マテリアルと組み合わせて1クリックでベイクできるUnityエディタプラグインです。

## クイックスタート

1. OpenUPM（`openupm add com.bluecogwheel.solidsprite`）、UPM Git URL（`https://github.com/BlueCogwheel/solidsprite.git?path=/Packages/com.bluecogwheel.solidsprite`）、`.tgz`、または `.unitypackage` から導入します。
2. **GameObject → 3D Object → SolidSprite**（または **Window → SolidSprite → Studio**、SceneビューへのPNG直接ドロップ）でオブジェクトを作成します。
3. **Source Sprite** に任意の2Dスプライトを設定（または **Browse...** ボタン／`.png`・`.psb` ファイルをドラッグ＆ドロップ）すると、Sceneビューにリアルタイムの3D押し出しプレビューが表示されます。
4. **Style Presets**（`Pixel Voxel` / `Tabletop Standee` / `Smooth Cutout` / `Reset`）を選ぶか、**Extrusion Depth**（押し出し厚）、**Alpha Cutoff**、**Pivot Alignment**、**Smooth Contours**、**Filter Mode**（`Point` / `Bilinear`）、**Rim Tint**、必要に応じて **Split Side Submesh** を調整します。
5. **Bake Mesh & Prefab** ボタン（複数選択時は **Tools > SolidSprite > Bake Selected**）をクリックすると、Undo対応で `.asset` メッシュと `.prefab` が書き出されます。

## 同梱マテリアルとインスペクター警告

- **Materials/SolidSprite-URPLit.mat**: シルエットシャドウ対応、180度反転対応法線、側面暗化（`_RimTint`）を備えたURP標準Litマテリアル。
- **Materials/SolidSprite-URPUnlit.mat**: 同じ `UnityPerMaterial` CBUFFER構成を持つ軽量Unlitマテリアル。
- **インスペクター内の自動警告**:
  - **Enable Read/Write on Asset**: PSD/PSBなどで読み取り不可の場合に1クリックでRead/Writeを有効化します。
  - **Mipmapガター警告**: 余白（ガター）が `2px` 未満でミップマップが有効な場合にエッジ滲みリスクを通知します。
  - **半透明フリンジ通知**: 半透明ピクセル（`0.05 < alpha < 0.95`）が `5%` を超える場合に通知します。

## ライセンスとサポート

- **ライセンス**: C#コード・シェーダーは **MPL-2.0**（`LICENSE.md`）、同梱サンプルは **CC0-1.0**（`Third-Party Notices.txt`）、`BlueCogwheel` ブランド表記は保護対象（`TRADEMARK.md`）。商用ゲームやベイク済みアセットへのロイヤリティやゲームソース公開義務はありません。
- **リポジトリ・不具合報告**: https://github.com/BlueCogwheel/solidsprite
- **お問い合わせ**: `bluecogwheel@gmail.com`
