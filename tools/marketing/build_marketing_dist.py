from __future__ import annotations

import argparse
from dataclasses import dataclass, field
import hashlib
from html.parser import HTMLParser
import json
from pathlib import Path
import re
import shutil
import subprocess
import sys
import tarfile
import zipfile

REPO_ROOT = Path(__file__).resolve().parents[2]
if str(REPO_ROOT) not in sys.path:
    sys.path.insert(0, str(REPO_ROOT))

from tools.marketing.assemble_trailer_and_gifs import GIF_NAMES, TrailerAndGifSpec, assemble_trailer_mp4, encode_bounded_gif
from tools.marketing.capture_unity_media import capture_unity_stills_and_turntables, find_unity6_exe
from tools.marketing.compose_storefront_images import compose_all_storefront_images
from tools.marketing.record_editor_ui import record_editor_ui_assets

ALLOWED_HTML_TAGS = frozenset({"p", "br", "strong", "b", "em", "e", "a"})
FORBIDDEN_STORE_URL_RE = re.compile(r"(itch\.io|booth\.pm)", re.IGNORECASE)


@dataclass
class MarketingDistConservationManifest:
    expected_asset_store_files: int = 13
    expected_itch_files: int = 13
    expected_booth_files: int = 11
    unaccounted_count: int = 0
    errors: list[str] = field(default_factory=list)


class _AssetStoreHtmlValidator(HTMLParser):
    def __init__(self) -> None:
        super().__init__()
        self.errors: list[str] = []

    def handle_starttag(self, tag: str, attrs: list[tuple[str, str | None]]) -> None:
        t = tag.lower()
        if t not in ALLOWED_HTML_TAGS:
            self.errors.append(f"Forbidden HTML tag: <{tag}>")
        for k, v in attrs:
            if k.lower() == "href" and v and FORBIDDEN_STORE_URL_RE.search(v):
                self.errors.append(f"Forbidden external store URL: {v}")


def validate_asset_store_html(html_text: str) -> list[str]:
    parser = _AssetStoreHtmlValidator()
    parser.feed(html_text)
    parser.close()
    if FORBIDDEN_STORE_URL_RE.search(html_text):
        msg = "Forbidden competitor storefront URL (itch.io/booth.pm) in Asset Store HTML."
        if msg not in parser.errors:
            parser.errors.append(msg)
    return parser.errors


def _sha256_file(path: Path) -> str:
    h = hashlib.sha256()
    with path.open("rb") as f:
        for chunk in iter(lambda: f.read(65536), b""):
            h.update(chunk)
    return h.hexdigest()


def _export_unitypackage(project_root: Path, out_pkg: Path) -> Path:
    unity_exe = find_unity6_exe()
    if unity_exe is None or not unity_exe.is_file():
        raise FileNotFoundError("Unity 6000.* Editor executable not found for -exportPackage.")
    u6_proj = project_root / ".build" / "u6_verify_proj"
    if not (u6_proj / "Assets").is_dir():
        raise FileNotFoundError(f"Staged Unity project missing: {u6_proj}")
    out_pkg.parent.mkdir(parents=True, exist_ok=True)
    log_path = project_root / ".build" / "unity_export_package.log"
    cmd = [
        str(unity_exe), "-projectPath", str(u6_proj), "-batchmode", "-nographics", "-quit",
        "-exportPackage", "Packages/com.bluecogwheel.solidsprite", str(out_pkg), "-logFile", str(log_path),
    ]
    proc = subprocess.run(cmd, capture_output=True, text=True, timeout=180, check=False)
    if proc.returncode != 0 or not out_pkg.is_file() or out_pkg.stat().st_size == 0:
        raise RuntimeError(f"Unity -exportPackage failed (rc={proc.returncode}). See {log_path}")
    return out_pkg


def _pack_upm_tgz(project_root: Path, out_dir: Path) -> Path:
    pkg_dir = project_root / "Packages" / "com.bluecogwheel.solidsprite"
    if not (pkg_dir / "package.json").is_file():
        raise FileNotFoundError(f"Missing UPM package.json under {pkg_dir}")
    out_dir.mkdir(parents=True, exist_ok=True)
    proc = subprocess.run(
        ["cmd", "/c", "npm", "pack", "--pack-destination", str(out_dir)],
        cwd=str(pkg_dir), capture_output=True, text=True, timeout=60, check=False,
    )
    if proc.returncode != 0:
        raise RuntimeError(f"npm pack failed: {proc.stderr[-300:]}")
    tgz_files = sorted(out_dir.glob("*.tgz"), key=lambda p: p.stat().st_mtime, reverse=True)
    if not tgz_files:
        raise FileNotFoundError("npm pack produced no .tgz archive.")
    tgz = tgz_files[0]
    with tarfile.open(tgz, "r:gz") as tf:
        names = {m.name for m in tf.getmembers() if m.isfile()}
    assets = {
        n for n in names
        if not n.endswith(".meta") and not n.endswith("package.json")
        and not any(part.endswith("~") for part in Path(n).parts)
    }
    metas = {n for n in names if n.endswith(".meta")}
    missing_meta = [a for a in sorted(assets) if f"{a}.meta" not in metas]
    orphan_meta = [m for m in sorted(metas) if m[:-5] not in assets and not (m[:-5] + "/") in {n.rstrip("/") + "/" for n in names}]
    if missing_meta:
        raise RuntimeError(f"UPM .tgz missing .meta files: {missing_meta[:5]}")
    if orphan_meta and any(m[:-5] not in names for m in orphan_meta):
        # Allow folder .meta entries when directory has files inside it
        bad_orphans = [m for m in orphan_meta if not any(n.startswith(m[:-5] + "/") for n in names)]
        if bad_orphans:
            raise RuntimeError(f"UPM .tgz contains orphan .meta files: {bad_orphans[:5]}")
    return tgz


def _write_storefront_copy(dist_dir: Path) -> None:
    asset_html = (
        "<p><strong>SolidSprite</strong> turns any 2D sprite, <em>Multiple</em>-mode spritesheet, or packed <em>SpriteAtlas</em> tile into a lit, shadow-casting 3D cutout mesh in Unity 6 URP with zero neighbor edge bleed and zero cropped-PNG clutter.</p>\n"
        "<p>Stop fighting square SpriteRenderer shadows, magenta URP shaders, broken atlas UVs, and tools that spam cropped PNGs and extra materials per sprite. SolidSprite is a 100% offline, deterministic C# tool that builds lean 3D standees and bakes static <em>.asset</em> Meshes and <em>.prefab</em> assets in one click—while keeping 50+ cutouts from one <em>SpriteAtlas</em> on a single texture and a single <em>SolidSprite/URP/Lit</em> material for clean SRP Batcher batching.</p>\n"
        "<p><strong>Key Features</strong></p>\n"
        "<p>• <em>Zero Cropped-PNG Clutter &amp; Packed Atlas UV Isolation</em>: CPU sub-rect pixel extraction with half-texel UV clamping slices directly from Multiple-mode sheets and SpriteAtlases with zero neighbor bleed—no duplicate cropped PNGs or material sprawl.</p>\n"
        "<p>• <em>Greedy-Merged Quads</em>: coplanar quad merging, Earcut caps, and interior-face culling cut side-wall triangle counts by up to 80% compared to naive voxel extrusion.</p>\n"
        "<p>• <em>True 2-Sided BackSprite &amp; Sculpted Relief</em>: Flat, Beveled, and Taubin-smoothed Inflated profiles with optional 3-submesh <em>BackSprite</em> and separate metallic rim material (never a flat blank back).</p>\n"
        "<p>• <em>Runtime C# API Included</em>: not Editor-only—call <em>SolidSpriteRuntimeBuilder.BuildMesh</em> at runtime for dynamic or procedural 3D cutouts.</p>\n"
        "<p>• <em>Turnkey Unity 6 URP 17+ Shaders</em>: includes SRP-Batcher-compatible <em>SolidSprite/URP/Lit</em> and <em>Unlit</em> shaders with 180-degree-flip-safe normals and silhouette-accurate shadow casting.</p>\n"
        "<p>• <em>1-Click Studio &amp; Workflow</em>: drag-and-drop PNGs directly into the Scene View or open <em>Window &gt; SolidSprite &gt; Studio</em> for live preview and one-click prefab baking.</p>\n"
        "<p><strong>Compatibility &amp; Package Contents</strong></p>\n"
        "<p>• <em>Unity Version</em>: Unity 6000.0+ (URP 17+), Fast Enter Playmode (Domain Reload disabled) compatible.<br>"
        "• <em>Included</em>: Full readable C# source, Runtime/Editor assembly definitions, URP Lit/Unlit shaders and materials, Quickstart &amp; HD-2D samples, and EN/JA documentation.<br>"
        "• <em>Third-Party Notice</em>: Asset uses sample sprites under CC0-1.0; see Third-Party Notices.txt file in package for details.</p>\n"
        "<p><strong>Known Limitations</strong></p>\n"
        "<p>• Targets <em>Unity 6+ URP 3D</em> only (Built-in Render Pipeline and HDRP shaders are not included).<br>"
        "• Source textures require <em>Read/Write Enabled</em> (a 1-click Fix button is built into the Inspector).<br>"
        "• Multi-frame flipbook mesh-array baking is not included in v1.0.</p>\n"
        "<p>Documentation &amp; support by <strong>BlueCogwheel</strong>: <a href=\"https://github.com/BlueCogwheel/solidsprite\">Documentation &amp; Issue Tracker</a> | Support: bluecogwheel@gmail.com</p>\n"
    )
    errs = validate_asset_store_html(asset_html)
    if errs:
        raise ValueError("Generated Asset Store HTML failed validation: " + "; ".join(errs))
    (dist_dir / "asset_store" / "description.html").write_text(asset_html, encoding="utf-8")

    itch_md = (
        "# SolidSprite — 2D Sprites to 3D Cutouts for Unity 6 URP\n\n"
        "Turn any 2D sprite, `Multiple`-mode spritesheet, or packed `SpriteAtlas` tile into a crisp, shadow-casting 3D cutout mesh in Unity 6 URP—with **zero UV bleed**, **zero cropped-PNG clutter**, and **1-click static prefab baking**.\n\n"
        "> **Paid Beta ($12.99 — 35% off $19.99 regular price):** Includes full C# source, all v1.x updates, and priority bug fixes.\n\n"
        "## Why SolidSprite?\n"
        "- **Zero Cropped-PNG Clutter (1-Atlas SRP Batcher Ready)**: CPU sub-rect pixel extraction with half-texel UV clamping slices directly from tight `SpriteAtlas` packs—50+ cutouts stay on **1 texture** and **1 `SolidSprite/URP/Lit` material** with zero neighbor bleed.\n"
        "- **Greedy-Merged Quads**: Coplanar quad merging + Earcut caps + interior-face culling cut side-wall triangles by up to 80% vs. naive per-pixel extrusion.\n"
        "- **True 2-Sided `BackSprite` & Sculpted Relief**: Choose crisp `Flat`, chamfered `Beveled`, or Taubin-smoothed `Inflated` profiles—plus optional 3-submesh `BackSprite` and separate Rim material (never a flat blank back).\n"
        "- **Runtime C# API Included**: Not Editor-only—generate dynamic or procedural 3D cutouts at runtime via `SolidSpriteRuntimeBuilder.BuildMesh`.\n"
        "- **Turnkey Unity 6 URP 17+ Shaders**: Includes `SolidSprite/URP/Lit` and `Unlit` shaders with flip-safe normals and silhouette `ShadowCaster` passes.\n"
        "- **1-Click Studio Workflow**: Drop a PNG into the Scene View or open `Window > SolidSprite > Studio` to preview and bake `.asset` Mesh + `.prefab` files with zero runtime overhead.\n\n"
        "## What's Included (`SolidSprite_v1.0.0_itch.zip`)\n"
        "- `SolidSprite_v1.0.0.unitypackage` & `com.bluecogwheel.solidsprite-1.0.0.tgz` (UPM tarball with `Quickstart` & `HD2D_Sample` samples)\n"
        "- Full readable C# source (`.asmdef`), URP Lit/Unlit shaders, `LICENSE.md`, `Third-Party Notices.txt`, `START-HERE.txt`, `SHA256SUMS.txt`, and EN/JA docs (`README.md`, `README_JA.md`)\n"
        "- **License**: Commercial use allowed in shipped games and client projects (single-individual / single-studio license; redistribution or resale of the tool itself is not permitted—see `LICENSE.md`).\n\n"
        "## Compatibility & Known Limitations\n"
        "- **Requires Unity 6000.0+ (3D URP 17+)**; Fast Enter Playmode (Domain Reload disabled) compatible. Built-in RP and HDRP are not supported.\n"
        "- Source textures require **Read/Write Enabled** (1-click **Enable Read/Write** fix button included in the Inspector).\n"
        "- Multi-frame flipbook mesh-array baking is not included in v1.0.\n\n"
        "Documentation & issue reports (**BlueCogwheel**): [Documentation & Issues](https://github.com/BlueCogwheel/solidsprite) | Support: `bluecogwheel@gmail.com`\n"
    )
    (dist_dir / "itch" / "description.md").write_text(itch_md, encoding="utf-8")

    booth_ja = (
        "SolidSprite — 2DスプライトからUnity 6 URP対応の3Dカットアウトメッシュをワンクリック生成\n\n"
        "SpriteRendererの四角い影やマゼンタシェーダー、大量の切り出しPNG管理から解放されます。\n"
        "単体PNG、Multipleモードのスプライトシート、SpriteAtlasから、隣接ピクセルのにじみゼロ・分割PNGの量産なしで軽量な3D立体メッシュを生成し、静的Mesh / Prefabとして1クリックでベイクできるUnityエディタ拡張＆ランタイムAPIです。\n"
        "※元の画像ファイルは一切変更しません（非破壊ワークフロー）。\n\n"
        "※重要※ Unity 6（6000.0+ / URP 17+）専用です。VRChat向けUnity 2022.3 LTS（Built-in RP）およびHDRP用のシェーダーは同梱されていません。\n\n"
        "■主な機能\n"
        "・アトラス分割PNGの量産不要＆Packed Atlas UV分離：CPUサブ矩形抽出＋ハーフテクセルUVクランプにより、タイトなSpriteAtlasでも隣接タイルの色移り・にじみゼロで立体化。50体以上のカットアウトを1テクスチャ＆1マテリアル（SolidSprite/URP/Lit）のままSRP Batcherで高速描画できます。\n"
        "・Greedy-Merged Quads：同一平面クアッド結合＋Earcutキャップ＋内部面カリングにより、単純なボクセル押し出しに比べ側面ポリゴン数を最大80%削減。\n"
        "・両面BackSprite＆立体プロファイル：Flat / Beveled / Inflated（Taubinスムージング）＋背面スプライト（BackSprite）＆3サブメッシュ・リムマテリアル対応。\n"
        "・ランタイムC# API同梱：エディタ専用ではなく、SolidSpriteRuntimeBuilder.BuildMesh により実行時の動的3Dカットアウト生成にも対応。\n"
        "・Unity 6 URP 17+ ネイティブ対応：180度反転対応法線とシルエット正確なShadowCasterパスを備えたSolidSprite/URP/Lit・Unlitシェーダーを標準同梱。\n"
        "・1クリックStudio：SceneビューへのPNG直接ドロップ、または Window > SolidSprite > Studio から即プレビュー＆ベイク。\n\n"
        "■動作環境\n"
        "・Unity 6000.0以降（3D URP 17+必須）\n"
        "・Domain Reload無効（Fast Enter Playmode）対応\n\n"
        "■同梱内容（SolidSprite_v1.0.0_booth.zip）\n"
        "・SolidSprite_v1.0.0.unitypackage\n"
        "・com.bluecogwheel.solidsprite-1.0.0.tgz（UPM形式・Quickstart / HD2D_Sampleサンプル同梱）\n"
        "・C#フルソースコード、URPシェーダー、日本語README（README_JA.md）、LICENSE.md、Third-Party Notices.txt、START-HERE.txt、START-HERE_JA.txt、SHA256SUMS.txt\n\n"
        "■導入方法\n"
        "1. Unity 6 (URP) プロジェクトに .unitypackage をインポート、または Package Manager（Add package from tarball）から .tgz を導入\n"
        "2. Window > SolidSprite > Studio を開く（またはPNGをSceneビューへドロップ）\n"
        "3. プリセットを選んで「Spawn in Scene」または「Bake Selected」をクリック\n\n"
        "■注意事項・利用規約\n"
        "・Built-in RP（VRChat等）およびHDRP環境はサポート対象外です。\n"
        "・元テクスチャは「Read/Write Enabled」が必要です（Inspector内のワンクリック修正ボタンで自動設定可能）。\n"
        "・連番フリップブックアニメーションのメッシュ配列ベイクはv1.0では非対応です。\n"
        "・ライセンス：商用利用可（単一法人／個人ライセンス・再配布および転売不可・同梱LICENSE.mdをご確認ください）。\n\n"
        "ドキュメント・お問い合わせ（BlueCogwheel）：https://github.com/BlueCogwheel/solidsprite / bluecogwheel@gmail.com\n"
    )
    (dist_dir / "booth" / "description_ja.txt").write_text(booth_ja, encoding="utf-8")


def _write_archive_zip(zip_path: Path, unitypkg: Path, upm_tgz: Path, include_ja_start: bool = False) -> None:
    zip_path.parent.mkdir(parents=True, exist_ok=True)
    start_here = (
        "SolidSprite v1.0.0 — Quickstart\n"
        "================================\n"
        "1. Import SolidSprite_v1.0.0.unitypackage into Unity 6 (URP 17+),\n"
        "   OR install the UPM tarball via Package Manager -> Add package from tarball.\n"
        "2. Open Window -> SolidSprite -> Studio.\n"
        "3. Select any Sprite or drop a PNG, choose a Style Preset, and click Spawn in Scene or Bake Selected.\n"
    )
    sums = f"{_sha256_file(unitypkg)}  {unitypkg.name}\n{_sha256_file(upm_tgz)}  {upm_tgz.name}\n"
    with zipfile.ZipFile(zip_path, "w", compression=zipfile.ZIP_DEFLATED) as zf:
        zf.write(unitypkg, arcname=unitypkg.name)
        zf.write(upm_tgz, arcname=upm_tgz.name)
        zf.writestr("START-HERE.txt", start_here)
        if include_ja_start:
            start_here_ja = (
                "SolidSprite v1.0.0 — クイックスタート\n"
                "======================================\n"
                "※Unity 6（6000.0+ / URP 17+）専用です（Built-in RP / VRChat / HDRP 非対応）。\n"
                "1. SolidSprite_v1.0.0.unitypackage をインポート、または Package Manager の\n"
                "   「Add package from tarball」から com.bluecogwheel.solidsprite-1.0.0.tgz を導入してください。\n"
                "2. メニューの Window -> SolidSprite -> Studio を開きます。\n"
                "3. スプライトを選択（またはPNGをSceneへドロップ）し、プリセットを選んで\n"
                "   「Spawn in Scene」または「Bake Selected」をクリックします。\n"
            )
            zf.writestr("START-HERE_JA.txt", start_here_ja)
        zf.writestr("SHA256SUMS.txt", sums)


def _verify_disable_domain_reload(project_root: Path) -> None:
    unity_exe = find_unity6_exe()
    if unity_exe is None or not unity_exe.is_file():
        raise FileNotFoundError("Unity 6000.* Editor executable not found for DisableDomainReload check.")
    u6_proj = project_root / ".build" / "u6_verify_proj"
    cs_path = u6_proj / "Assets" / "Editor" / "SolidSpriteDisableDomainReloadCheck.cs"
    cs_path.parent.mkdir(parents=True, exist_ok=True)
    cs_path.write_text(
        """#if UNITY_EDITOR
using System;
using UnityEditor;
using UnityEngine;

namespace SolidSprite.Qa
{
    public static class SolidSpriteDisableDomainReloadCheck
    {
        public static void Verify()
        {
            bool prevEnabled = EditorSettings.enterPlayModeOptionsEnabled;
            EnterPlayModeOptions prevOpts = EditorSettings.enterPlayModeOptions;
            try
            {
                EditorSettings.enterPlayModeOptionsEnabled = true;
                EditorSettings.enterPlayModeOptions = EnterPlayModeOptions.DisableDomainReload;
                var spr = AssetDatabase.LoadAssetAtPath<Sprite>("Assets/MarketingInput/hero_character_femalePerson_idle.png");
                if (spr == null) throw new InvalidOperationException("Missing hero sprite for DisableDomainReload check.");
                var go = new GameObject("DomainReloadVerify");
                var auth = go.AddComponent<SolidSpriteAuthoring>();
                auth.Sprite = spr;
                SolidSprite.Editor.AssetBaker.BakeToPaths(auth, "Assets/MarketingBaked/DomainReloadTest_Mesh.asset", "Assets/MarketingBaked/DomainReloadTest.prefab");
                var bakedMesh = AssetDatabase.LoadAssetAtPath<Mesh>("Assets/MarketingBaked/DomainReloadTest_Mesh.asset");
                if (bakedMesh == null || bakedMesh.vertexCount == 0)
                    throw new InvalidOperationException("BakeToPaths produced empty mesh under DisableDomainReload.");
                UnityEngine.Object.DestroyImmediate(go);
                Debug.Log("SOLIDSPRITE_DISABLE_DOMAIN_RELOAD_OK");
            }
            finally
            {
                EditorSettings.enterPlayModeOptionsEnabled = prevEnabled;
                EditorSettings.enterPlayModeOptions = prevOpts;
            }
        }
    }
}
#endif
""",
        encoding="utf-8",
    )
    log_path = project_root / ".build" / "unity_domain_reload_check.log"
    try:
        cmd = [
            str(unity_exe), "-projectPath", str(u6_proj), "-batchmode", "-nographics", "-quit",
            "-executeMethod", "SolidSprite.Qa.SolidSpriteDisableDomainReloadCheck.Verify", "-logFile", str(log_path),
        ]
        proc = subprocess.run(cmd, capture_output=True, text=True, timeout=120, check=False)
        log_text = log_path.read_text(encoding="utf-8", errors="replace") if log_path.is_file() else ""
        if proc.returncode != 0 or "SOLIDSPRITE_DISABLE_DOMAIN_RELOAD_OK" not in log_text:
            raise RuntimeError(f"DisableDomainReload check failed (rc={proc.returncode}). See {log_path}")
    finally:
        if cs_path.exists():
            cs_path.unlink()


def bundle_packages_and_copy(project_root: Path, dist_dir: Path) -> None:
    _verify_disable_domain_reload(project_root)
    unitypkg = _export_unitypackage(project_root, dist_dir / "asset_store" / "SolidSprite_v1.0.0.unitypackage")
    upm_tgz = _pack_upm_tgz(project_root, project_root / ".build" / "upm_pack")
    _write_storefront_copy(dist_dir)

    itch_ss = dist_dir / "itch" / "screenshots"
    itch_ss.mkdir(parents=True, exist_ok=True)
    for ss in sorted((dist_dir / "asset_store" / "screenshots").glob("*.png")):
        shutil.copy2(ss, itch_ss / ss.name)

    _write_archive_zip(dist_dir / "itch" / "SolidSprite_v1.0.0_itch.zip", unitypkg, upm_tgz)
    _write_archive_zip(dist_dir / "booth" / "SolidSprite_v1.0.0_booth.zip", unitypkg, upm_tgz, include_ja_start=True)


def _zip_has_required_entries(zip_path: Path) -> bool:
    if not zip_path.is_file():
        return False
    with zipfile.ZipFile(zip_path, "r") as zf:
        names = set(zf.namelist())
    return "START-HERE.txt" in names and "SHA256SUMS.txt" in names


def verify_conservation(dist_dir: Path) -> bool:
    if not dist_dir.is_dir():
        return False
    manifest = MarketingDistConservationManifest()
    as_dir, it_dir, bo_dir = dist_dir / "asset_store", dist_dir / "itch", dist_dir / "booth"
    html_p = as_dir / "description.html"
    if not html_p.is_file() or validate_asset_store_html(html_p.read_text(encoding="utf-8")):
        return False
    required_files = [
        html_p,
        as_dir / "SolidSprite_v1.0.0.unitypackage",
        as_dir / "trailer_40s.mp4",
        it_dir / "description.md",
        it_dir / "cover_630x500.png",
        it_dir / "banner_960x300.png",
        bo_dir / "description_ja.txt",
    ]
    if any(not p.is_file() for p in required_files):
        return False
    if not _zip_has_required_entries(it_dir / "SolidSprite_v1.0.0_itch.zip"):
        return False
    if not _zip_has_required_entries(bo_dir / "SolidSprite_v1.0.0_booth.zip"):
        return False
    as_files = [p for p in as_dir.rglob("*") if p.is_file()]
    it_files = [p for p in it_dir.rglob("*") if p.is_file()]
    bo_files = [p for p in bo_dir.rglob("*") if p.is_file()]
    if len(as_files) != manifest.expected_asset_store_files:
        return False
    if len(it_files) != manifest.expected_itch_files:
        return False
    if len(bo_files) != manifest.expected_booth_files:
        return False
    for gif in it_dir.rglob("*.gif"):
        if gif.stat().st_size > 3_000_000:
            return False
    return True


def run_pipeline(project_root: Path, dist_dir: Path) -> MarketingDistConservationManifest:
    if not project_root.is_dir():
        raise FileNotFoundError(f"Project root not found: {project_root}")
    raw_dir = dist_dir / "_raw"
    capture_unity_stills_and_turntables(project_root, raw_dir)
    record_editor_ui_assets(raw_dir)
    compose_all_storefront_images(raw_dir, project_root / "branding", dist_dir)
    assemble_trailer_mp4(
        [raw_dir / n for n in ("clip_hook_dragdrop.mp4", "clip_relief.mp4", "clip_wireframe_atlas.mp4", "clip_50_batch.mp4")],
        [],
        dist_dir / "asset_store" / "trailer_40s.mp4",
    )
    for src_name, gif_name in zip(("clip_hook_dragdrop.mp4", "clip_relief.mp4", "clip_wireframe_atlas.mp4"), GIF_NAMES):
        out_gif = encode_bounded_gif(raw_dir / src_name, dist_dir / "itch" / "gifs" / gif_name, TrailerAndGifSpec().max_gif_bytes)
        (dist_dir / "booth" / "gallery").mkdir(parents=True, exist_ok=True)
        (dist_dir / "booth" / "gallery" / gif_name).write_bytes(out_gif.read_bytes())
    bundle_packages_and_copy(project_root, dist_dir)
    if not verify_conservation(dist_dir):
        raise RuntimeError("Marketing dist conservation check failed.")
    as_n = len([p for p in (dist_dir / "asset_store").rglob("*") if p.is_file()])
    it_n = len([p for p in (dist_dir / "itch").rglob("*") if p.is_file()])
    bo_n = len([p for p in (dist_dir / "booth").rglob("*") if p.is_file()])
    m = MarketingDistConservationManifest()
    m.unaccounted_count = abs(as_n - m.expected_asset_store_files) + abs(it_n - m.expected_itch_files) + abs(bo_n - m.expected_booth_files)
    return m


def main() -> int:
    parser = argparse.ArgumentParser(description="SolidSprite GTM Release Bundler")
    parser.add_argument("--verify-conservation", action="store_true")
    parser.add_argument("--bundle-only", action="store_true")
    parser.add_argument("--project-root", type=Path, default=REPO_ROOT)
    parser.add_argument("--dist-dir", type=Path, default=REPO_ROOT / "marketing_dist")
    args = parser.parse_args()
    if args.verify_conservation:
        ok = verify_conservation(args.dist_dir)
        print(json.dumps({"conservation_ok": ok, "dist_dir": str(args.dist_dir)}))
        return 0 if ok else 1
    if args.bundle_only:
        bundle_packages_and_copy(args.project_root, args.dist_dir)
        return 0 if verify_conservation(args.dist_dir) else 1
    run_pipeline(args.project_root, args.dist_dir)
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
