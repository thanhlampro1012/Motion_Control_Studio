"""Deterministically generates the multi-resolution native Windows icon (16, 32, 48, 256 px)
for Motion Control Studio (#247A79 Teal rounded shield + stylized hand/pointer vector motif).
100% project-owned procedural artwork (zero external assets or fonts required).
"""

from __future__ import annotations

import io
import struct
from pathlib import Path
from PIL import Image, ImageDraw


def render_icon_frame(size: int) -> bytes:
    # Supersample 4x for crisp anti-aliased edges at every DPI
    ss = max(size * 4, 256)
    img = Image.new("RGBA", (ss, ss), (0, 0, 0, 0))
    draw = ImageDraw.Draw(img)

    pad = int(ss * 0.06)
    radius = int(ss * 0.23)

    # Outer teal badge (#1B5E5D border + #247A79 fill)
    draw.rounded_rectangle(
        [pad, pad, ss - pad, ss - pad],
        radius=radius,
        fill=(36, 122, 121, 255),
        outline=(19, 78, 77, 255),
        width=max(2, ss // 36),
    )

    # Subtle inner highlight ring
    in_pad = int(ss * 0.11)
    draw.rounded_rectangle(
        [in_pad, in_pad, ss - in_pad, ss - in_pad],
        radius=int(radius * 0.82),
        outline=(110, 231, 183, 88),
        width=max(2, ss // 48),
    )

    # Stylized minimal open-hand / precision pointer emblem in crisp white (#F8FAFC)
    white = (248, 250, 252, 255)
    amber = (251, 191, 36, 255)

    # Precision active aura ring around index fingertip
    tip_cx, tip_cy = int(ss * 0.46), int(ss * 0.25)
    aura_r = int(ss * 0.105)
    draw.ellipse(
        [tip_cx - aura_r, tip_cy - aura_r, tip_cx + aura_r, tip_cy + aura_r],
        outline=amber,
        width=max(3, ss // 30),
    )

    # Four vertical fingers + thumb (clean geometric capsules)
    fw = max(4, int(ss * 0.075))
    fingers = [
        (0.34, 0.36, 0.58),  # ring
        (0.46, 0.24, 0.58),  # index/primary pointer reaching into amber ring
        (0.58, 0.30, 0.58),  # middle
        (0.70, 0.39, 0.60),  # pinky
    ]
    for fx, top_y, bot_y in fingers:
        cx = int(ss * fx)
        y0 = int(ss * top_y)
        y1 = int(ss * bot_y)
        draw.rounded_rectangle(
            [cx - fw // 2, y0, cx + fw // 2, y1],
            radius=fw // 2,
            fill=white,
        )

    # Palm base
    draw.rounded_rectangle(
        [int(ss * 0.30), int(ss * 0.50), int(ss * 0.74), int(ss * 0.78)],
        radius=int(ss * 0.12),
        fill=white,
    )

    # Angled thumb on left
    draw.line(
        [(int(ss * 0.23), int(ss * 0.54)), (int(ss * 0.34), int(ss * 0.67))],
        fill=white,
        width=int(fw * 1.1),
    )
    tr = int(fw * 0.55)
    tx, ty = int(ss * 0.23), int(ss * 0.54)
    draw.ellipse([tx - tr, ty - tr, tx + tr, ty + tr], fill=white)

    # Teal motion arc accent inside palm (#247A79)
    draw.arc(
        [int(ss * 0.39), int(ss * 0.57), int(ss * 0.65), int(ss * 0.73)],
        start=15,
        end=165,
        fill=(36, 122, 121, 255),
        width=max(3, ss // 32),
    )

    final_img = img.resize((size, size), Image.Resampling.LANCZOS)
    buf = io.BytesIO()
    final_img.save(buf, format="PNG")
    return buf.getvalue()


def build_ico(output_path: Path) -> None:
    sizes = [16, 32, 48, 256]
    png_blobs = [render_icon_frame(s) for s in sizes]

    header = struct.pack("<HHH", 0, 1, len(sizes))
    entries = bytearray()
    offset = 6 + 16 * len(sizes)

    for s, blob in zip(sizes, png_blobs):
        w_byte = 0 if s >= 256 else s
        h_byte = 0 if s >= 256 else s
        entries.extend(
            struct.pack(
                "<BBBBHHII",
                w_byte,
                h_byte,
                0,
                0,
                1,
                32,
                len(blob),
                offset,
            )
        )
        offset += len(blob)

    output_path.parent.mkdir(parents=True, exist_ok=True)
    with output_path.open("wb") as fh:
        fh.write(header)
        fh.write(entries)
        for blob in png_blobs:
            fh.write(blob)


if __name__ == "__main__":
    repo_root = Path(__file__).resolve().parent.parent
    target = repo_root / "src" / "MotionControl.App" / "Assets" / "MotionControlStudio.ico"
    build_ico(target)
    print(f"Generated {target} ({target.stat().st_size} bytes)")

    ext_icons_dir = repo_root / "browser-extension" / "icons"
    ext_icons_dir.mkdir(parents=True, exist_ok=True)
    for px in (16, 48, 128):
        icon_file = ext_icons_dir / f"icon{px}.png"
        icon_file.write_bytes(render_icon_frame(px))
        print(f"Generated {icon_file} ({icon_file.stat().st_size} bytes)")
