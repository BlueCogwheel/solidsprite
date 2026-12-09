<p align="center">
  <img src="docs/media/solidsprite_logo.png" alt="SolidSprite logo" width="112" />
</p>

<h1 align="center">SolidSprite</h1>

<p align="center">
  <strong>Unity 6 URP 17+ 向け CPU完結・2Dスプライト 3D切り出しメッシュ生成ツール</strong>
</p>

<p align="center">
  <a href="https://openupm.com/packages/com.bluecogwheel.solidsprite/"><img src="https://img.shields.io/npm/v/com.bluecogwheel.solidsprite?label=openupm&amp;registry_uri=https://package.openupm.com&amp;color=38BDF8" alt="OpenUPM" /></a>
  <a href="https://github.com/BlueCogwheel/solidsprite/releases"><img src="https://img.shields.io/github/v/release/BlueCogwheel/solidsprite?color=0EA5E9" alt="GitHub Release" /></a>
  <a href="LICENSE.md"><img src="https://img.shields.io/badge/license-MPL--2.0-blue" alt="MPL-2.0 License" /></a>
  <img src="https://img.shields.io/badge/Unity-6000.0%2B%20(URP%2017%2B)-0F172A" alt="Unity 6000.0+ URP 17+" />
</p>

<p align="center">
  <a href="README.md">English README</a> ·
  <a href="https://github.com/BlueCogwheel/solidsprite/releases">Releases</a> ·
  <a href="LICENSE.md">MPL-2.0 ライセンス</a> ·
  <a href="TRADEMARK.md">ブランド規定</a>
</p>

---

![SolidSprite 比較イメージ](docs/media/hero_split.png)

SolidSprite は、単体 PNG、`Multiple` モードのスプライトシート、`SpriteAtlas`、PSD/PSB スプライトから水密で軽量な 3D 切り出しメッシュを生成し、Unity 6 (URP 17) の SRP Batcher 互換マテリアルと組み合わせて 1 クリックで `.asset` メッシュ & `.prefab` にベイクできるオープンソースツールです。ランタイム API（`SolidSpriteRuntimeBuilder.BuildMesh`）にも対応しています。

| ドラッグ＆ドロップ・リアルタイム影 | ベベル / 膨らみ造形・背面スプライト | グリーディメッシュ・アトラス UV 保護 |
| :---: | :---: | :---: |
| ![Sceneへのドラッグ＆ドロップ](docs/media/dragdrop_shadow.gif) | ![立体レリーフと背面スプライト](docs/media/relief_backsprite.gif) | ![ワイヤーフレームとUVクランプ](docs/media/atlas_wireframe.gif) |

## 主な機能

- **ビット並列・二軸グリーディメッシャー**: T-ジャンクション縫合と Earcut 三角分割により、ボクセル押し出しより大幅に少ないポリゴン数で水密な 3D メッシュを生成します。
- **輪郭スムージングと立体レリーフ**: Marching Squares + RDP 輪郭簡略化、細線保護デスペックル、微小アイランド除去、アルファブリード拡張に加え、`Flat` / `Beveled` / `Inflated`（C2 5次ドーム）プロファイルと Taubin 平滑化を搭載。
- **正確な UV クランプと SpriteAtlas 分離**: ローカル空間のハーフテクセル OPC UV クランプ（`Point` / `Bilinear`）と 2D アフィン変換により、アトラス内の隣接スプライト滲みを防ぎます。
- **Unity 6 URP 17 専用シェーダー**: `SolidSprite/URP/Lit` および `SolidSprite/URP/Unlit` は単一 `UnityPerMaterial` CBUFFER を共有（SRP Batcher 互換）。シルエットシャドウ、180°反転対応法線、`_RimTint` 側面暗化、側面サブメッシュ分離や `BackSprite` に対応。
- **1クリック制作ワークフロー**: Scene ビューのリアルタイムプレビュー、**SolidSprite Studio** ウィンドウ、Scene へのドラッグ＆ドロップ、一括ベイク、コライダー自動生成を標準装備。

![SolidSprite Studio UI](docs/media/studio_ui.png)

## 動作要件

- **Unity 6000.0+**（3D Universal Render Pipeline **URP 17.0+**）
- **.NET 8 SDK** *(任意 — ヘッドレス版コア単体テスト 151 件および CLI スモーク検証を実行する場合のみ)*

> **サポート対象**: Unity 6+ URP 3D 専用です。Built-in RP / HDRP 用シェーダーおよびパラパラアニメ（Aseprite 連番）一括ベイクは v1.0.0 の対象外です。

## インストール方法

### 1. OpenUPM（推奨）
```sh
openupm add com.bluecogwheel.solidsprite
```

### 2. Unity Package Manager (Git URL)
Unity の `Window > Package Manager > + > Add package from git URL...` に以下を入力します：
```text
https://github.com/BlueCogwheel/solidsprite.git?path=/Packages/com.bluecogwheel.solidsprite
```

### 3. UPM Tarball (`.tgz`)
[Releases](https://github.com/BlueCogwheel/solidsprite/releases) から `com.bluecogwheel.solidsprite-1.0.0.tgz` をダウンロードし、`Window > Package Manager > + > Add package from tarball...` から導入します。

### 4. `.unitypackage`
[Releases](https://github.com/BlueCogwheel/solidsprite/releases) から `SolidSprite_v1.0.0.unitypackage` をダウンロードし、`Assets > Import Package > Custom Package...` からインポートします。

## クイックスタート

1. **GameObject > 3D Object > SolidSprite**（または **Window > SolidSprite > Studio**、Scene ビューへの `.png` / `.psb` 直接ドロップ）でオブジェクトを作成します。
2. **Source Sprite** に任意の 2D スプライトを設定します（テクスチャの **Read/Write Enabled** が必要です。未設定時は Inspector に 1 クリック修正ボタンが表示されます）。
3. **Style Preset**（`Pixel Voxel` / `Tabletop Standee` / `Smooth Cutout`）を選ぶか、押し出し厚・輪郭・フィルタ等を調整します。
4. **Bake Mesh & Prefab** を押すと、ランタイム負荷ゼロの静的 `.asset` メッシュと `.prefab` が書き出されます。

## ライセンスと商用ゲーム利用 FAQ

| 対象 | ライセンス | 内容 |
| :--- | :--- | :--- |
| C# コード・URP シェーダー | **[MPL-2.0](LICENSE.md)** | ファイル単位のコピーレフト（オープンソース） |
| Quickstart / HD-2D サンプル | **CC0-1.0** | パブリックドメイン（[Third-Party Notices](Packages/com.bluecogwheel.solidsprite/Third-Party%20Notices.txt)） |
| `BlueCogwheel` 名称・ロゴ | **All Rights Reserved** | パブリッシャー商標保護（[TRADEMARK.md](TRADEMARK.md)） |

### 商用ゲーム・インディーゲーム・モバイル/コンソール（`IL2CPP`）で使えますか？
**はい。ロイヤリティ無料・ゲーム本体のソース公開義務も一切ありません。** MPL-2.0（第 3.3 項 *Larger Work*）により、SolidSprite を組み込んだ商用ゲームのビルドやベイク済み `.asset` / `.prefab` の配布を行っても、ゲーム側のソースコードを公開する必要はありません。

### ゲーム内のクレジット表記は必要ですか？
不要です（任意）。表記いただける場合は *SolidSprite by BlueCogwheel* としていただければ幸いです。

### ツール本体を再配布・再販する場合はどうなりますか？
SolidSprite 本体を再配布または販売する第三者は、BlueCogwheel の著作権表示と MPL-2.0 ライセンス表記を保持し、本ツールが MPL-2.0 のオープンソースであることを明示した上で、改変した SolidSprite ファイルのソースコードを公開し、[TRADEMARK.md](TRADEMARK.md) に従い **BlueCogwheel** のロゴ・ブランド表記を除去する必要があります。

## メンテナンス方針・お問い合わせ

本リポジトリは個人による **ソロ・オープンソース公開（現状有姿・ベストエフォート対応）** です。

- **不具合報告・ご要望**: [Issue Templates](.github/ISSUE_TEMPLATE/bug_report.yml) よりご報告ください。
- **外部からの Pull Request**: 原則クローズとしています（[CONTRIBUTING.md](CONTRIBUTING.md) 参照）。
- **セキュリティ報告**: 脆弱性の非公開報告については [SECURITY.md](SECURITY.md) をご覧ください。
- **連絡先**: `bluecogwheel@gmail.com`

---

<p align="center">
  <a href="https://github.com/BlueCogwheel">
    <img src="docs/media/bluecogwheel_banner_light.png#gh-light-mode-only" alt="Maintained by BlueCogwheel" width="220" />
    <img src="docs/media/bluecogwheel_banner_dark.png#gh-dark-mode-only" alt="Maintained by BlueCogwheel" width="220" />
  </a>
</p>
