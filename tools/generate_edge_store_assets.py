"""
Generates pixel-exact PNG graphic assets required by Microsoft Edge Add-ons Partner Center:
- packaging/edge-store/store_logo_300x300.png (300x300)
- packaging/edge-store/promo_tile_440x280.png (440x280)
- packaging/edge-store/screenshot_1280x800.png (1280x800)
"""
from __future__ import annotations

from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

REPO_ROOT = Path(__file__).resolve().parent.parent
OUT_DIR = REPO_ROOT / "packaging" / "edge-store"
OUT_DIR.mkdir(parents=True, exist_ok=True)

BG_DARK = (17, 22, 27)
SURFACE = (26, 34, 42)
TEAL = (46, 155, 153)
TEAL_SOFT = (36, 122, 121)
WHITE = (241, 245, 249)
MUTED = (182, 194, 207)


def load_font(size: int, bold: bool = False) -> ImageFont.FreeTypeFont | ImageFont.ImageFont:
    candidates = (
        ["C:/Windows/Fonts/segoeuib.ttf", "C:/Windows/Fonts/arialbd.ttf"]
        if bold
        else ["C:/Windows/Fonts/segoeui.ttf", "C:/Windows/Fonts/arial.ttf"]
    )
    for path in candidates:
        if Path(path).exists():
            return ImageFont.truetype(path, size)
    return ImageFont.load_default()


def build_store_logo() -> None:
    img = Image.new("RGBA", (300, 300), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)
    draw.rounded_rectangle((14, 14, 286, 286), radius=54, fill=BG_DARK, outline=TEAL, width=6)

    icon_path = REPO_ROOT / "browser-extension" / "icons" / "icon128.png"
    if icon_path.exists():
        ic = Image.open(icon_path).convert("RGBA").resize((196, 196), Image.Resampling.LANCZOS)
        img.alpha_composite(ic, (52, 52))
    else:
        draw.ellipse((70, 70, 230, 230), outline=TEAL, width=14)
        draw.ellipse((118, 118, 182, 182), fill=TEAL)

    out = OUT_DIR / "store_logo_300x300.png"
    img.save(out, format="PNG")
    print(f"Wrote {out} ({img.size})")


def build_promo_tile() -> None:
    img = Image.new("RGBA", (440, 280), BG_DARK)
    draw = ImageDraw.Draw(img)
    draw.rounded_rectangle((12, 12, 428, 268), radius=20, fill=SURFACE, outline=TEAL_SOFT, width=2)

    icon_path = REPO_ROOT / "browser-extension" / "icons" / "icon128.png"
    if icon_path.exists():
        ic = Image.open(icon_path).convert("RGBA").resize((92, 92), Image.Resampling.LANCZOS)
        img.alpha_composite(ic, (34, 42))

    f_title = load_font(26, bold=True)
    f_sub = load_font(16, bold=False)
    f_pill = load_font(13, bold=True)

    draw.text((144, 52), "Motion Control", fill=WHITE, font=f_title)
    draw.text((144, 84), "Studio · Tab Bridge", fill=TEAL, font=load_font(20, bold=True))
    draw.text((34, 158), "Hands-free YouTube, Lectures & Google Slides", fill=WHITE, font=f_sub)
    draw.text((34, 184), "Local Windows Native Messaging · Zero Cloud", fill=MUTED, font=load_font(14))

    badges = ["100% Offline", "0 Network", "MIT Open Source"]
    bx = 34
    for b in badges:
        bw = int(draw.textlength(b, font=f_pill)) + 20
        draw.rounded_rectangle((bx, 222, bx + bw, 250), radius=12, fill=BG_DARK, outline=TEAL, width=1)
        draw.text((bx + 10, 228), b, fill=WHITE, font=f_pill)
        bx += bw + 10

    out = OUT_DIR / "promo_tile_440x280.png"
    img.convert("RGB").save(out, format="PNG")
    print(f"Wrote {out} ({img.size})")


def build_store_screenshot() -> None:
    img = Image.new("RGBA", (1280, 800), BG_DARK)
    draw = ImageDraw.Draw(img)

    # Top clean caption bar
    draw.rectangle((0, 0, 1280, 108), fill=SURFACE)
    draw.line((0, 108, 1280, 108), fill=TEAL_SOFT, width=2)

    icon_path = REPO_ROOT / "browser-extension" / "icons" / "icon128.png"
    if icon_path.exists():
        ic = Image.open(icon_path).convert("RGBA").resize((64, 64), Image.Resampling.LANCZOS)
        img.alpha_composite(ic, (36, 22))

    draw.text((118, 22), "Motion Control Studio — Local Browser Tab Bridge (100% Offline)", fill=WHITE, font=load_font(26, bold=True))
    draw.text(
        (118, 60),
        "Control YouTube, lectures & Google Slides via local Native Messaging Named Pipe · Zero network sockets · Zero data collection",
        fill=MUTED,
        font=load_font(16),
    )

    # Embed real WPF UI screenshot cleanly centered inside framed panel
    ui_shot_path = REPO_ROOT / "docs" / "assets" / "ui-profiles-light.png"
    if ui_shot_path.exists():
        shot = Image.open(ui_shot_path).convert("RGBA")
        max_w, max_h = 1140, 634
        ratio = min(max_w / shot.width, max_h / shot.height)
        new_size = (int(shot.width * ratio), int(shot.height * ratio))
        shot_resized = shot.resize(new_size, Image.Resampling.LANCZOS)
        ox = (1280 - new_size[0]) // 2
        oy = 128 + (652 - new_size[1]) // 2
        draw.rounded_rectangle(
            (ox - 4, oy - 4, ox + new_size[0] + 4, oy + new_size[1] + 4),
            radius=10,
            outline=TEAL,
            width=3,
        )
        img.alpha_composite(shot_resized, (ox, oy))

    out = OUT_DIR / "screenshot_1280x800.png"
    img.convert("RGB").save(out, format="PNG")
    print(f"Wrote {out} ({img.size})")


if __name__ == "__main__":
    build_store_logo()
    build_promo_tile()
    build_store_screenshot()
