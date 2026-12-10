"""Regenerate the authored SVG, PNG and Windows icon. Requires Pillow only.

Run: python assets/generate_icon.py
The same vector coordinates drive the SVG and supersampled raster rendering.
No downloaded artwork, fonts, or brand marks are used.
"""

from pathlib import Path
import math
import struct
from io import BytesIO
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent
SIZES = (16, 20, 24, 32, 40, 48, 64, 128, 256)
SCALE = 4
EDGE = 256 * SCALE
START = (140, 111)
CURVES = (
    ((158, 100), (177, 80), (172, 60)),
    ((203, 73), (220, 108), (210, 135)),
    ((202, 158), (178, 161), (159, 148)),
    ((149, 142), (141, 135), (136, 133)),
    ((147, 130), (149, 118), (140, 111)),
)


def rotated(point, turns):
    x, y = point[0] - 128, point[1] - 128
    angle = turns * 2 * math.pi / 3
    return (128 + x * math.cos(angle) - y * math.sin(angle),
            128 + x * math.sin(angle) + y * math.cos(angle))


def blade_polygon(turns):
    points = [rotated(START, turns)]
    start = START
    for a, b, end in CURVES:
        for step in range(1, 41):
            t = step / 40
            u = 1 - t
            xy = tuple(u**3 * start[i] + 3 * u*u*t * a[i] +
                       3 * u*t*t * b[i] + t**3 * end[i] for i in (0, 1))
            points.append(rotated(xy, turns))
        start = end
    return [(round(x * SCALE), round(y * SCALE)) for x, y in points]


def render():
    image = Image.new("RGBA", (EDGE, EDGE))
    draw = ImageDraw.Draw(image)
    draw.rounded_rectangle((8*SCALE,8*SCALE,248*SCALE-1,248*SCALE-1),
                           52*SCALE, fill=(21,28,36,255))
    for turns in range(3):
        draw.polygon(blade_polygon(turns), fill=(105,219,188,255))
    draw.ellipse((120*SCALE,120*SCALE,136*SCALE,136*SCALE), fill=(105,219,188,255))
    return image


def svg():
    path = "M140 111 " + " ".join("C" + " ".join(f"{x} {y}" for x,y in segment)
                                    for segment in CURVES) + " Z"
    blades = "\n".join(f'  <path d="{path}" transform="rotate({angle} 128 128)" fill="#69dbbc"/>'
                       for angle in (0, 120, 240))
    return f'''<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" role="img" aria-label="Surface Fan">
  <rect x="8" y="8" width="240" height="240" rx="52" fill="#151c24"/>
{blades}
  <circle cx="128" cy="128" r="8" fill="#69dbbc"/>
</svg>
'''


def main():
    ROOT.mkdir(parents=True, exist_ok=True)
    (ROOT / "surface-fan.svg").write_text(svg(), encoding="utf-8")
    master = render()
    frames = {}
    for size in SIZES:
        frames[size] = master.resize((size, size), Image.Resampling.LANCZOS)
    frames[256].save(ROOT / "surface-fan-256.png")
    # Explicit PNG-backed ICO directory preserves every requested Windows DPI size.
    chunks = []
    for size in SIZES:
        buffer = BytesIO()
        frames[size].save(buffer, format="PNG")
        chunks.append(buffer.getvalue())
    offset = 6 + 16 * len(SIZES)
    directory = bytearray(struct.pack("<HHH", 0, 1, len(SIZES)))
    for size, chunk in zip(SIZES, chunks):
        directory.extend(struct.pack("<BBBBHHII", size % 256, size % 256,
                                     0, 0, 1, 32, len(chunk), offset))
        offset += len(chunk)
    (ROOT / "surface-fan.ico").write_bytes(bytes(directory) + b"".join(chunks))
    with Image.open(ROOT / "surface-fan.ico") as result:
        assert result.ico.sizes() == {(x, x) for x in SIZES}
        assert result.convert("RGBA").getpixel((0,0))[3] == 0
    print("Generated SVG, transparent PNG, and ICO sizes: " + ", ".join(map(str, SIZES)))


if __name__ == "__main__":
    main()
