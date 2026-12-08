from __future__ import annotations

import argparse
from dataclasses import dataclass
import json
from pathlib import Path
import shutil
import struct
import sys
from typing import TYPE_CHECKING

if TYPE_CHECKING:
    from PIL import Image, ImageFont

REPO_ROOT = Path(__file__).resolve().parents[2]
if str(REPO_ROOT) not in sys.path:
    sys.path.insert(0, str(REPO_ROOT))


@dataclass(frozen=True)
class StorefrontImageSpec:
    asset_store_icon_160: str = "asset_store/key_images/icon_160x160.png"
    asset_store_card_420: str = "asset_store/key_images/card_420x280.png"
    asset_store_cover_1950: str = "asset_store/key_images/cover_1950x1300.png"
    asset_store_social_1200: str = "asset_store/key_images/social_1200x630.png"
    itch_cover_630: str = "itch/cover_630x500.png"
    itch_banner_960: str = "itch/banner_960x300.png"
    booth_square_1200: str = "booth/gallery/01_1200x1200.png"


EXPECTED_DIMENSIONS: dict[str, tuple[int, int]] = {
    "asset_store/key_images/icon_160x160.png": (160, 160),
    "asset_store/key_images/card_420x280.png": (420, 280),
    "asset_store/key_images/cover_1950x1300.png": (1950, 1300),
    "asset_store/key_images/social_1200x630.png": (1200, 630),
    **{f"asset_store/screenshots/{i:02d}_2400x1600.png": (2400, 1600) for i in range(1, 7)},
    "itch/cover_630x500.png": (630, 500),
    "itch/banner_960x300.png": (960, 300),
    **{f"booth/gallery/{i:02d}_1200x1200.png": (1200, 1200) for i in range(1, 7)},
}

ITCH_MAX_BYTES = 3_000_000


def _load_font(size: int, bold: bool = True) -> ImageFont.FreeTypeFont | ImageFont.ImageFont:
    from PIL import ImageFont
    fonts_dir = Path(__file__).resolve().parent / "fonts"
    candidates = (
        [
            fonts_dir / "HyperlegibleSans-Bold.ttf",
            Path("C:/Windows/Fonts/segoeuib.ttf"),
            Path("C:/Windows/Fonts/arialbd.ttf"),
        ]
        if bold
        else [
            fonts_dir / "HyperlegibleSans-Regular.ttf",
            Path("C:/Windows/Fonts/segoeui.ttf"),
            Path("C:/Windows/Fonts/arial.ttf"),
        ]
    )
    for p in candidates:
        if p.is_file():
            return ImageFont.truetype(str(p), size=size)
    return ImageFont.load_default()


def _extend_center_divider(img: Image.Image) -> Image.Image:
    from PIL import ImageDraw
    rgba = img.convert("RGBA")
    w, h = rgba.size
    px = rgba.load()
    sample_y = h // 3
    cyan_xs = [
        x for x in range(max(0, w // 2 - 40), min(w, w // 2 + 40))
        if px[x, sample_y][0] < 120 and px[x, sample_y][1] > 150 and px[x, sample_y][2] > 200
    ]
    if cyan_xs:
        draw = ImageDraw.Draw(rgba)
        draw.rectangle([(min(cyan_xs), 0), (max(cyan_xs), h)], fill=(56, 189, 248, 255))
    return rgba


def _fit_contain_slate(img: Image.Image, target_w: int, target_h: int, top_pad: int = 120) -> Image.Image:
    from PIL import Image
    canvas = Image.new("RGB", (target_w, target_h), (15, 23, 42))
    avail_h = max(1, target_h - top_pad - 36)
    src_w, src_h = img.size
    scale = min(target_w / src_w, avail_h / src_h)
    nw, nh = max(1, int(round(src_w * scale))), max(1, int(round(src_h * scale)))
    resized = img.resize((nw, nh), Image.Resampling.LANCZOS)
    x0 = (target_w - nw) // 2
    y0 = top_pad + (avail_h - nh) // 2
    canvas.paste(resized, (x0, y0))
    return canvas


def _crop_hero_tight(hero: Image.Image) -> Image.Image:
    """Keep full width and full head/boots clearance so zero pixels crop across cards."""
    w, h = hero.size
    return hero.crop((0, int(h * 0.04), w, int(h * 0.98)))


def _fit_contain_color(
    img: Image.Image,
    target_w: int,
    target_h: int,
    bg: tuple[int, int, int] = (46, 56, 75),
    top_pad: int = 0,
    bottom_pad: int = 0,
) -> Image.Image:
    from PIL import Image
    canvas = Image.new("RGB", (target_w, target_h), bg)
    avail_h = max(1, target_h - top_pad - bottom_pad)
    src_w, src_h = img.size
    scale = min(target_w / src_w, avail_h / src_h)
    nw, nh = max(1, int(round(src_w * scale))), max(1, int(round(src_h * scale)))
    resized = img.resize((nw, nh), Image.Resampling.LANCZOS)
    x0 = (target_w - nw) // 2
    y0 = top_pad + (avail_h - nh) // 2
    canvas.paste(resized, (x0, y0))
    return canvas


def _compose_ss_studio_2400(raw_ui: Image.Image, label: str) -> Image.Image:
    from PIL import Image, ImageDraw
    w, h = raw_ui.size
    scene = raw_ui.crop((int(w * 0.25), int(h * 0.04), int(w * 0.59), int(h * 0.56)))
    studio = raw_ui.crop((int(w * 0.595), int(h * 0.04), w, int(h * 0.55)))
    canvas = Image.new("RGB", (2400, 1600), (11, 17, 32))
    # Place Scene View (left) and SolidSprite Studio (right) side-by-side to fill 2400x1600
    s_scale = min(1140 / scene.width, 1340 / scene.height)
    sw, sh = int(round(scene.width * s_scale)), int(round(scene.height * s_scale))
    sx, sy = 48, 152 + (1380 - sh) // 2
    canvas.paste(scene.resize((sw, sh), Image.Resampling.LANCZOS), (sx, sy))

    i_scale = min(1130 / studio.width, 1340 / studio.height)
    iw, ih = int(round(studio.width * i_scale)), int(round(studio.height * i_scale))
    ix, iy = 2400 - 48 - iw, 152 + (1380 - ih) // 2
    canvas.paste(studio.resize((iw, ih), Image.Resampling.LANCZOS), (ix, iy))

    draw = ImageDraw.Draw(canvas)
    draw.rectangle([(sx, sy), (sx + sw, sy + sh)], outline=(56, 189, 248, 140), width=2)
    draw.rectangle([(ix, iy), (ix + iw, iy + ih)], outline=(56, 189, 248, 140), width=2)
    return _draw_callout_pill(canvas, label)


def _draw_footer_lockup(
    canvas: Image.Image,
    logo: Image.Image,
    bar_h: int,
    title: str,
    subtitle: str,
    attribution: str = "by BlueCogwheel",
    title_size: int = 44,
    sub_size: int = 22,
    attr_size: int = 18,
) -> Image.Image:
    from PIL import Image, ImageDraw
    rgba = canvas.convert("RGBA")
    w, h = rgba.size
    y_bar = h - bar_h
    draw = ImageDraw.Draw(rgba)
    draw.rectangle([(0, y_bar), (w, h)], fill=(11, 17, 32, 255))
    draw.line([(0, y_bar), (w, y_bar)], fill=(56, 189, 248, 170), width=max(1, bar_h // 55))

    pad_x = max(14, int(round(w * 0.032)))
    icon_box = int(round(bar_h * 0.72))
    icon_y = y_bar + (bar_h - icon_box) // 2
    rgba = _paste_logo(rgba, logo, icon_box, (pad_x, icon_y))

    draw = ImageDraw.Draw(rgba)
    tx = pad_x + icon_box + max(10, int(round(bar_h * 0.16)))
    t_font = _load_font(title_size, True)
    s_font = _load_font(sub_size, False)
    tb = draw.textbbox((0, 0), title, font=t_font)
    sb = draw.textbbox((0, 0), subtitle, font=s_font) if subtitle else (0, 0, 0, 0)
    th = tb[3] - tb[1]
    sh = sb[3] - sb[1] if subtitle else 0
    gap = max(4, int(round(bar_h * 0.08))) if subtitle else 0
    total_th = th + gap + sh
    ty = y_bar + (bar_h - total_th) // 2 - tb[1]
    draw.text((tx - tb[0], ty), title, font=t_font, fill=(248, 250, 252, 255))
    if subtitle:
        sy = y_bar + (bar_h - total_th) // 2 + th + gap - sb[1]
        draw.text((tx - sb[0], sy), subtitle, font=s_font, fill=(125, 211, 252, 255))

    if attribution and w >= 550:
        a_font = _load_font(attr_size, False)
        ab = draw.textbbox((0, 0), attribution, font=a_font)
        aw, ah = ab[2] - ab[0], ab[3] - ab[1]
        ax = w - pad_x - aw - ab[0]
        ay = y_bar + (bar_h - ah) // 2 - ab[1]
        draw.text((ax, ay), attribution, font=a_font, fill=(148, 163, 184, 255))

    return rgba


def _draw_bottom_tags(canvas: Image.Image, tags: list[tuple[str, tuple[int, int, int, int]]], pill_h: int = 48, font_size: int = 24, margin_b: int = 34) -> Image.Image:
    from PIL import Image, ImageDraw
    rgba = canvas.convert("RGBA")
    w, h = rgba.size
    overlay = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    draw = ImageDraw.Draw(overlay)
    font = _load_font(font_size, True)
    n = len(tags)
    slot_w = w / n
    y0 = h - margin_b - pill_h
    for idx, (text, accent) in enumerate(tags):
        bbox = draw.textbbox((0, 0), text, font=font)
        tw, th = bbox[2] - bbox[0], bbox[3] - bbox[1]
        pw = tw + 40
        cx = int(round((idx + 0.5) * slot_w))
        x0 = max(12, min(w - pw - 12, cx - pw // 2))
        draw.rounded_rectangle(
            (x0, y0, x0 + pw, y0 + pill_h),
            radius=10,
            fill=(11, 17, 32, 224),
            outline=accent,
            width=2,
        )
        tx = round(x0 + (pw - tw) / 2.0 - bbox[0])
        ty = round(y0 + (pill_h - th) / 2.0 - bbox[1])
        draw.text((tx, ty), text, font=font, fill=(248, 250, 252, 255))
    return Image.alpha_composite(rgba, overlay).convert("RGB")


def _draw_top_right_badge(canvas: Image.Image, text: str, pill_h: int = 60, font_size: int = 28, margin_r: int = 44, y0: int = 44) -> Image.Image:
    from PIL import Image, ImageDraw
    rgba = canvas.convert("RGBA")
    w, h = rgba.size
    overlay = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    draw = ImageDraw.Draw(overlay)
    font = _load_font(font_size, True)
    bbox = draw.textbbox((0, 0), text, font=font)
    tw, th = bbox[2] - bbox[0], bbox[3] - bbox[1]
    pw = tw + 44
    x0 = w - margin_r - pw
    draw.rounded_rectangle(
        (x0, y0, x0 + pw, y0 + pill_h),
        radius=12,
        fill=(11, 17, 32, 228),
        outline=(56, 189, 248, 210),
        width=2,
    )
    tx = round(x0 + (pw - tw) / 2.0 - bbox[0])
    ty = round(y0 + (pill_h - th) / 2.0 - bbox[1])
    draw.text((tx, ty), text, font=font, fill=(125, 211, 252, 255))
    return Image.alpha_composite(rgba, overlay).convert("RGB")


def _compose_booth_studio_1200(raw_ui: Image.Image, label: str) -> Image.Image:
    from PIL import Image
    w, h = raw_ui.size
    scene = raw_ui.crop((int(w * 0.24), int(h * 0.04), int(w * 0.59), int(h * 0.56)))
    studio = raw_ui.crop((int(w * 0.595), int(h * 0.04), w, int(h * 0.55)))
    canvas = Image.new("RGB", (1200, 1200), (11, 17, 32))
    max_w = 1144
    max_panel_h = 515
    s_scale = min(max_w / scene.width, max_panel_h / scene.height)
    sw, sh = int(round(scene.width * s_scale)), int(round(scene.height * s_scale))
    canvas.paste(scene.resize((sw, sh), Image.Resampling.LANCZOS), ((1200 - sw) // 2, 120))
    i_scale = min(max_w / studio.width, max_panel_h / studio.height)
    iw, ih = int(round(studio.width * i_scale)), int(round(studio.height * i_scale))
    y_studio = 120 + sh + 16
    canvas.paste(studio.resize((iw, ih), Image.Resampling.LANCZOS), ((1200 - iw) // 2, y_studio))
    return _draw_callout_pill(canvas, label, pill_h=66, font_size=34, x0=36, y0=30)


def _compose_booth_relief_grid_1200(raw_relief: Image.Image, label: str) -> Image.Image:
    """Arrange the 4 horizontal relief/BackSprite styles into a full-bleed 2x2 grid."""
    from PIL import Image, ImageDraw
    w, h = raw_relief.size
    y0, y1 = int(h * 0.12), int(h * 0.92)
    quads = [
        (raw_relief.crop((int(w * 0.02), y0, int(w * 0.27), y1)), "FLAT"),
        (raw_relief.crop((int(w * 0.26), y0, int(w * 0.51), y1)), "BEVELED"),
        (raw_relief.crop((int(w * 0.50), y0, int(w * 0.75), y1)), "INFLATED"),
        (raw_relief.crop((int(w * 0.74), y0, int(w * 0.98), y1)), "BACKSPRITE RIM"),
    ]
    canvas = Image.new("RGB", (1200, 1200), (11, 17, 32))
    cell_w, cell_h = 576, 512
    positions = [(20, 124), (604, 124), (20, 656), (604, 656)]
    draw = ImageDraw.Draw(canvas)
    font = _load_font(24, True)
    for (crop_img, tag), (px, py) in zip(quads, positions):
        tile = _fit_cover(crop_img, cell_w, cell_h)
        canvas.paste(tile, (px, py))
        draw.rectangle([(px, py), (px + cell_w, py + cell_h)], outline=(56, 189, 248, 120), width=2)
        bbox = draw.textbbox((0, 0), tag, font=font)
        tw, th = bbox[2] - bbox[0], bbox[3] - bbox[1]
        pw, ph = tw + 28, 42
        bx, by = px + (cell_w - pw) // 2, py + cell_h - ph - 14
        draw.rounded_rectangle((bx, by, bx + pw, by + ph), radius=8, fill=(11, 17, 32), outline=(56, 189, 248))
        draw.text((bx + 14 - bbox[0], by + (ph - th) // 2 - bbox[1]), tag, font=font, fill=(248, 250, 252))
    return _draw_callout_pill(canvas, label, pill_h=66, font_size=34, x0=36, y0=30)


def _fit_cover(img: Image.Image, target_w: int, target_h: int) -> Image.Image:
    from PIL import Image
    src_w, src_h = img.size
    scale = max(target_w / src_w, target_h / src_h)
    nw, nh = max(target_w, int(round(src_w * scale))), max(target_h, int(round(src_h * scale)))
    resized = img.resize((nw, nh), Image.Resampling.LANCZOS)
    x0 = (nw - target_w) // 2
    y0 = (nh - target_h) // 2
    return resized.crop((x0, y0, x0 + target_w, y0 + target_h))


def _add_bottom_scrim(base: Image.Image, height_frac: float = 0.38, max_alpha: int = 195) -> Image.Image:
    from PIL import Image, ImageDraw
    rgba = base.convert("RGBA")
    w, h = rgba.size
    scrim = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    draw = ImageDraw.Draw(scrim)
    y_start = int(h * (1.0 - height_frac))
    for y in range(y_start, h):
        t = (y - y_start) / max(1, h - y_start)
        a = int(max_alpha * (t ** 1.35))
        draw.line([(0, y), (w, y)], fill=(10, 15, 28, a))
    return Image.alpha_composite(rgba, scrim)


def _paste_logo(canvas: Image.Image, logo: Image.Image, box_px: int, pos: tuple[int, int]) -> Image.Image:
    from PIL import Image
    icon = logo.convert("RGBA").resize((box_px, box_px), Image.Resampling.LANCZOS)
    layer = Image.new("RGBA", canvas.size, (0, 0, 0, 0))
    layer.paste(icon, pos, icon)
    return Image.alpha_composite(canvas.convert("RGBA"), layer)


def _draw_callout_pill(
    canvas: Image.Image,
    title: str,
    pill_h: int = 74,
    font_size: int = 38,
    x0: int = 48,
    y0: int = 44,
) -> Image.Image:
    from PIL import Image, ImageDraw
    rgba = canvas.convert("RGBA")
    overlay = Image.new("RGBA", rgba.size, (0, 0, 0, 0))
    draw = ImageDraw.Draw(overlay)
    font = _load_font(font_size, bold=True)
    bbox = draw.textbbox((0, 0), title, font=font)
    tw, th = bbox[2] - bbox[0], bbox[3] - bbox[1]
    accent_inset_x = 18
    accent_w = 5
    accent_gap = 14
    pad_r = 24
    accent_inset_y = max(12, int(round(pill_h * 0.22)))
    x1 = round(x0 + accent_inset_x + accent_w + accent_gap + tw + pad_r)
    y1 = y0 + pill_h
    draw.rounded_rectangle(
        (x0, y0, x1, y1),
        radius=14,
        fill=(14, 19, 31, 228),
        outline=(255, 255, 255, 42),
        width=2,
    )
    draw.rounded_rectangle(
        (x0 + accent_inset_x, y0 + accent_inset_y, x0 + accent_inset_x + accent_w, y1 - accent_inset_y),
        radius=2,
        fill=(56, 189, 248, 255),
    )
    text_x = round(x0 + accent_inset_x + accent_w + accent_gap - bbox[0])
    text_y = round(y0 + (pill_h - th) / 2.0 - bbox[1])
    draw.text((text_x, text_y), title, font=font, fill=(248, 250, 252, 255))
    return Image.alpha_composite(rgba, overlay).convert("RGB")


def compose_all_storefront_images(raw_dir: Path, branding_dir: Path, dist_dir: Path) -> list[Path]:
    if not raw_dir.is_dir():
        raise FileNotFoundError(f"Missing raw_dir: {raw_dir}")
    if not branding_dir.is_dir():
        raise FileNotFoundError(f"Missing branding_dir: {branding_dir}")
    from PIL import Image, ImageDraw

    icon_160_src = branding_dir / "exports" / "solidsprite-assetstore-160.png"
    logo_1024_src = branding_dir / "exports" / "solidsprite-icon-transparent-1024.png"
    hero_src = raw_dir / "shot_01_hero_split.png"
    for req in (icon_160_src, logo_1024_src, hero_src):
        if not req.is_file():
            raise FileNotFoundError(f"Missing required asset: {req}")

    hero = _extend_center_divider(Image.open(hero_src).convert("RGBA"))
    hero_tight = _crop_hero_tight(hero)
    logo = Image.open(logo_1024_src).convert("RGBA")
    emitted: list[Path] = []

    key_dir = dist_dir / "asset_store" / "key_images"
    ss_dir = dist_dir / "asset_store" / "screenshots"
    itch_dir = dist_dir / "itch"
    booth_dir = dist_dir / "booth" / "gallery"
    for d in (key_dir, ss_dir, itch_dir, booth_dir):
        d.mkdir(parents=True, exist_ok=True)

    # 1. Asset Store Icon (160x160, ZERO text)
    icon_out = key_dir / "icon_160x160.png"
    shutil.copy2(icon_160_src, icon_out)
    emitted.append(icon_out)

    # 2. Asset Store Social (1200x630, full head clearance + crisp footer lockup)
    social_top = _fit_contain_color(hero_tight.convert("RGB"), 1200, 482, bg=(38, 48, 66))
    social_canvas = Image.new("RGBA", (1200, 630), (11, 17, 32, 255))
    social_canvas.paste(social_top.convert("RGBA"), (0, 0))
    social = _draw_footer_lockup(
        social_canvas,
        logo,
        bar_h=148,
        title="SolidSprite",
        subtitle="2D Sprites to 3D Cutouts · Unity 6 URP",
        attribution="by BlueCogwheel",
        title_size=54,
        sub_size=26,
        attr_size=22,
    )
    social_out = key_dir / "social_1200x630.png"
    social.convert("RGB").save(social_out, optimize=True)
    emitted.append(social_out)

    # 3. Asset Store Card (420x280, zero overlap footer bar)
    card_top = _fit_cover(hero_tight, 420, 206)
    card_canvas = Image.new("RGBA", (420, 280), (11, 17, 32, 255))
    card_canvas.paste(card_top.convert("RGBA"), (0, 0))
    card = _draw_footer_lockup(
        card_canvas,
        logo,
        bar_h=74,
        title="SolidSprite",
        subtitle="2D → 3D Cutouts",
        attribution="",
        title_size=24,
        sub_size=14,
    )
    card_out = key_dir / "card_420x280.png"
    card.convert("RGB").save(card_out, optimize=True)
    emitted.append(card_out)

    # 4. Asset Store Cover (1950x1300, hero + high-contrast footer lockup)
    cover_top = _fit_cover(hero_tight, 1950, 1020)
    cover_canvas = Image.new("RGBA", (1950, 1300), (11, 17, 32, 255))
    cover_canvas.paste(cover_top.convert("RGBA"), (0, 0))
    cover = _draw_footer_lockup(
        cover_canvas,
        logo,
        bar_h=280,
        title="SolidSprite",
        subtitle="2D Sprites to 3D Cutouts · Unity 6 URP",
        attribution="by BlueCogwheel",
        title_size=92,
        sub_size=42,
        attr_size=34,
    )
    cover_out = key_dir / "cover_1950x1300.png"
    cover.convert("RGB").save(cover_out, optimize=True)
    emitted.append(cover_out)

    # 5. Asset Store 6x Screenshots (2400x1600) + BOOTH 6x Full-Bleed Square Gallery (1200x1200)
    shots = [
        ("shot_01_hero_split.png", "2D Sprite \u2192 3D Cutout"),
        ("shot_02_atlas_uv.png", "Packed Atlas UV Isolation"),
        ("shot_03_wireframe.png", "Greedy-Merged Quads"),
        ("shot_04_relief_backsprite.png", "Relief & BackSprite Rim"),
        ("shot_05_studio_ui.png", "Live SolidSprite Studio"),
        ("shot_06_batching_shadows.png", "50+ SRP-Batched Cutouts"),
    ]
    for idx, (raw_name, label) in enumerate(shots, start=1):
        src_p = raw_dir / raw_name
        if not src_p.is_file():
            raise FileNotFoundError(f"Missing raw shot: {src_p}")
        img = hero.convert("RGB") if raw_name == "shot_01_hero_split.png" else Image.open(src_p).convert("RGB")
        w, h = img.size

        if raw_name == "shot_05_studio_ui.png":
            ss_img = _compose_ss_studio_2400(img, label)
            booth_img = _compose_booth_studio_1200(img, label)
        else:
            if raw_name == "shot_01_hero_split.png":
                ss_crop = hero_tight.convert("RGB")
                ss_img = _draw_callout_pill(_fit_cover(ss_crop, 2400, 1600), label)
                ss_img = _draw_bottom_tags(
                    ss_img,
                    [("2D INPUT", (148, 163, 184, 210)), ("3D WATERTIGHT MESH", (56, 189, 248, 230))],
                )
                b_top = _fit_contain_color(ss_crop, 1200, 880, bg=(38, 48, 66), top_pad=16, bottom_pad=84)
                b_canvas = Image.new("RGBA", (1200, 1200), (11, 17, 32, 255))
                b_tagged = _draw_bottom_tags(
                    b_top,
                    [("2D", (148, 163, 184, 210)), ("3D CUTOUT", (56, 189, 248, 230))],
                    pill_h=44,
                    font_size=24,
                    margin_b=20,
                )
                b_canvas.paste(b_tagged.convert("RGBA"), (0, 0))
                booth_img = _draw_footer_lockup(
                    b_canvas,
                    logo,
                    bar_h=320,
                    title="SolidSprite",
                    subtitle="Unity 6 URP · 1-Click 2D → 3D Mesh",
                    attribution="by BlueCogwheel",
                    title_size=68,
                    sub_size=30,
                    attr_size=22,
                ).convert("RGB")
            elif raw_name == "shot_02_atlas_uv.png":
                ss_img = _draw_callout_pill(_fit_cover(img, 2400, 1600), label)
                ss_img = _draw_bottom_tags(
                    ss_img,
                    [("PACKED ATLAS TILE", (148, 163, 184, 210)), ("ZERO-BLEED 3D MESH", (56, 189, 248, 230))],
                )
                booth_base = _fit_contain_color(img, 1200, 1200, bg=(46, 56, 75), top_pad=110, bottom_pad=90)
                booth_img = _draw_callout_pill(booth_base, label, pill_h=68, font_size=34, x0=36, y0=30)
                booth_img = _draw_bottom_tags(
                    booth_img,
                    [("ATLAS TILE", (148, 163, 184, 210)), ("ZERO-BLEED 3D", (56, 189, 248, 230))],
                    pill_h=46,
                    font_size=24,
                    margin_b=26,
                )
            elif raw_name == "shot_03_wireframe.png":
                ss_crop = img.crop((0, int(h * 0.14), w, int(h * 0.96)))
                ss_img = _draw_callout_pill(_fit_cover(ss_crop, 2400, 1600), label)
                ss_img = _draw_bottom_tags(
                    ss_img,
                    [("NAIVE EXTRUSION", (251, 146, 60, 220)), ("GREEDY-MERGED (-80% TRIS)", (56, 189, 248, 230))],
                )
                booth_base = _fit_contain_color(img, 1200, 1200, bg=(46, 56, 75), top_pad=110, bottom_pad=90)
                booth_img = _draw_callout_pill(booth_base, label, pill_h=68, font_size=34, x0=36, y0=30)
                booth_img = _draw_bottom_tags(
                    booth_img,
                    [("NAIVE", (251, 146, 60, 220)), ("GREEDY (-80% TRIS)", (56, 189, 248, 230))],
                    pill_h=46,
                    font_size=24,
                    margin_b=26,
                )
            elif raw_name == "shot_04_relief_backsprite.png":
                ss_img = _draw_callout_pill(_fit_contain_color(img, 2400, 1600, bg=(46, 56, 75)), label)
                ss_img = _draw_bottom_tags(
                    ss_img,
                    [
                        ("FLAT", (148, 163, 184, 210)),
                        ("BEVELED", (56, 189, 248, 210)),
                        ("INFLATED", (56, 189, 248, 210)),
                        ("BACKSPRITE RIM", (250, 204, 21, 220)),
                    ],
                )
                booth_img = _compose_booth_relief_grid_1200(img, label)
            else:  # shot_06_batching_shadows.png
                ss_crop = img.crop((0, int(h * 0.22), w, h))
                ss_img = _draw_callout_pill(_fit_cover(ss_crop, 2400, 1600), label)
                ss_img = _draw_top_right_badge(ss_img, "1 Texture · 1 Material · SRP Batcher")
                booth_base = _fit_cover(img.crop((int(w * 0.06), int(h * 0.28), int(w * 0.94), h)), 1200, 1200)
                booth_img = _draw_callout_pill(booth_base, label, pill_h=68, font_size=34, x0=36, y0=30)
                booth_img = _draw_bottom_tags(
                    booth_img,
                    [("1 TEXTURE · 1 MATERIAL · SRP BATCHER", (56, 189, 248, 230))],
                    pill_h=46,
                    font_size=24,
                    margin_b=26,
                )

        ss_out = ss_dir / f"{idx:02d}_2400x1600.png"
        ss_img.save(ss_out, optimize=True)
        emitted.append(ss_out)

        booth_out = booth_dir / f"{idx:02d}_1200x1200.png"
        booth_img.save(booth_out, optimize=True)
        emitted.append(booth_out)

    # 6. itch.io Cover (630x500) & Banner (960x300)
    itch_base = Image.new("RGBA", (630, 500), (11, 17, 32, 255))
    itch_top = _fit_cover(hero_tight, 630, 384).convert("RGBA")
    itch_base.paste(itch_top, (0, 0))
    itch_cover = _draw_footer_lockup(
        itch_base,
        logo,
        bar_h=116,
        title="SolidSprite",
        subtitle="2D Sprites to 3D Cutouts",
        attribution="by BlueCogwheel",
        title_size=38,
        sub_size=19,
        attr_size=15,
    )
    ic_out = itch_dir / "cover_630x500.png"
    itch_cover.convert("RGB").save(ic_out, optimize=True)
    emitted.append(ic_out)

    banner_bg = Image.new("RGBA", (960, 300), (11, 17, 32, 255))
    hero_right = _fit_contain_color(hero_tight.convert("RGB"), 468, 300, bg=(38, 48, 66)).convert("RGBA")
    banner_bg.paste(hero_right, (492, 0))
    bdraw = ImageDraw.Draw(banner_bg)
    bdraw.line([(491, 0), (491, 300)], fill=(56, 189, 248, 220), width=3)
    itch_banner = _paste_logo(banner_bg, logo, 108, (30, 96))
    db = ImageDraw.Draw(itch_banner)
    db.text((150, 82), "SolidSprite", font=_load_font(50, True), fill=(248, 250, 252, 255))
    db.text((152, 148), "2D Sprites to 3D Cutouts · Unity 6 URP", font=_load_font(16, False), fill=(125, 211, 252, 255))
    db.text((152, 180), "by BlueCogwheel", font=_load_font(15, False), fill=(148, 163, 184, 255))
    ib_out = itch_dir / "banner_960x300.png"
    itch_banner.convert("RGB").save(ib_out, optimize=True)
    emitted.append(ib_out)

    return emitted


def _read_png_dims(path: Path) -> tuple[int, int]:
    data = path.read_bytes()
    if len(data) < 24 or data[:8] != b"\x89PNG\r\n\x1a\n":
        raise ValueError(f"Invalid PNG header: {path}")
    return struct.unpack(">II", data[16:24])


def verify_image_dimensions_and_sizes(dist_dir: Path) -> list[str]:
    errors: list[str] = []
    for rel, (ew, eh) in EXPECTED_DIMENSIONS.items():
        p = dist_dir / rel
        if not p.is_file():
            errors.append(f"Missing required image: {rel}")
            continue
        w, h = _read_png_dims(p)
        if (w, h) != (ew, eh):
            errors.append(f"Dimension mismatch for {rel}: expected {ew}x{eh}, got {w}x{h}")
        if rel.startswith("itch/") and p.stat().st_size > ITCH_MAX_BYTES:
            errors.append(f"itch.io image exceeds {ITCH_MAX_BYTES} bytes: {rel} ({p.stat().st_size} bytes)")
    return errors


def main() -> int:
    parser = argparse.ArgumentParser(description="SolidSprite Multi-Storefront Key-Image Compositor")
    parser.add_argument("--validate-only", action="store_true")
    parser.add_argument("--raw-dir", type=Path, default=REPO_ROOT / "marketing_dist" / "_raw")
    parser.add_argument("--branding-dir", type=Path, default=REPO_ROOT / "branding")
    parser.add_argument("--dist-dir", type=Path, default=REPO_ROOT / "marketing_dist")
    args = parser.parse_args()

    if args.validate_only:
        errs = verify_image_dimensions_and_sizes(args.dist_dir)
        print(json.dumps({"valid": len(errs) == 0, "errors": errs}, indent=2))
        return 0 if not errs else 1

    compose_all_storefront_images(args.raw_dir, args.branding_dir, args.dist_dir)
    errs = verify_image_dimensions_and_sizes(args.dist_dir)
    if errs:
        raise RuntimeError("Validation failed after composition: " + "; ".join(errs))
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
