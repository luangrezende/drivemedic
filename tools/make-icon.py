"""Draws the Overtune mark into src/Overtune.Desktop/Assets/overtune.ico (the exe icon) and docs/images/logo.png.

Same drawing as BrandMark in src/Overtune.Desktop/Views/CleanerStyles.axaml, on a 64-unit grid: a tachometer leaning
forward (skewed 9 degrees) with the needle in the redline. Small sizes get thicker strokes and drop the needle.
Requires Pillow: python tools/make-icon.py
"""

import math
import pathlib

from PIL import Image, ImageDraw

ROOT = pathlib.Path(__file__).resolve().parent.parent
TILE = (0x1C, 0x1C, 0x1F, 255)
WHITE = (0xF2, 0xF2, 0xF2, 255)
RED = (0xFF, 0x1E, 0x2D, 255)
SUPER = 8  # draw 8x larger, then shrink, for smooth edges


def point(cx, cy, r, degrees):
    t = math.radians(degrees)
    return cx + r * math.cos(t), cy + r * math.sin(t)


def dot(d, x, y, radius, fill):
    d.ellipse((x - radius, y - radius, x + radius, y + radius), fill=fill)


def mark(size):
    k = size * SUPER / 64
    small = size <= 24
    white_w, red_w, needle_w = (
        (9, 12, 0) if small else (7, 10, 6) if size <= 32 else (6.5, 9, 5.5)
    )
    canvas = Image.new("RGBA", (round(64 * k),) * 2, (0, 0, 0, 0))
    ImageDraw.Draw(canvas).rounded_rectangle(
        (0, 0, 64 * k - 1, 64 * k - 1), radius=14 * k, fill=TILE
    )

    gauge = Image.new("RGBA", canvas.size, (0, 0, 0, 0))
    d = ImageDraw.Draw(gauge)
    cx, cy, r = 32 * k, 35 * k, 19 * k

    def arc(start, end, width, color):
        w = width * k
        box = (cx - r - w / 2, cy - r - w / 2, cx + r + w / 2, cy + r + w / 2)
        d.arc(box, start, end, fill=color, width=round(w))

    arc(135, 315, white_w, WHITE)
    dot(d, *point(cx, cy, r, 135), white_w * k / 2, WHITE)
    arc(315, 405, red_w, RED)
    if needle_w:
        tip = (48.7 * k, 37.9 * k)
        d.line((cx, cy, *tip), fill=RED, width=round(needle_w * k))
        dot(d, *tip, needle_w * k / 2, RED)
    if not small and size > 32:
        dot(d, cx, cy, 4.5 * k, WHITE)

    skew = math.tan(math.radians(9))
    gauge = gauge.transform(
        gauge.size, Image.AFFINE, (1, skew, -5.5 * k, 0, 1, 0), resample=Image.BICUBIC
    )
    canvas.alpha_composite(gauge)
    return canvas.resize((size, size), Image.LANCZOS)


def main():
    sizes = [16, 24, 32, 48, 64, 128, 256]
    images = [mark(s) for s in sizes]
    ico = ROOT / "src" / "Overtune.Desktop" / "Assets" / "overtune.ico"
    ico.parent.mkdir(parents=True, exist_ok=True)
    images[-1].save(
        ico, format="ICO", sizes=[(s, s) for s in sizes], append_images=images[:-1]
    )
    images[-1].save(ROOT / "docs" / "images" / "logo.png")
    print(ico)


if __name__ == "__main__":
    main()
