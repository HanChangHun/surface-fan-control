"""Regenerate the authored SVG, PNG and Windows icon. Requires Pillow only.

Run: python assets/generate_icon.py
The same vector coordinates drive the SVG and supersampled raster rendering.
No downloaded artwork, fonts, or brand marks are used.
"""

from pathlib import Path
import struct
from io import BytesIO
from PIL import Image, ImageDraw

ROOT = Path(__file__).resolve().parent
SIZES = (16, 20, 24, 32, 40, 48, 64, 128, 256)
SCALE = 4
EDGE = 256 * SCALE
START = (120, 104)
CURVES = (
    ((105, 94), (99, 77), (108, 62)),
    ((116, 47), (137, 43), (151, 54)),
    ((170, 69), (165, 88), (146, 101)),
    ((141, 105), (138, 110), (137, 115)),
    ((132, 108), (126, 105), (120, 104)),
)


def rotated(point, turns):
    x, y = point[0] - 128, point[1] - 128
    for _ in range(turns):
        x, y = -y, x
    return (128 + x, 128 + y)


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
    mask = Image.new("L", (EDGE, EDGE))
    ImageDraw.Draw(mask).rounded_rectangle(
        (8*SCALE, 8*SCALE, 248*SCALE-1, 248*SCALE-1), 52*SCALE, fill=255)
    gradient = Image.new("RGBA", (EDGE, EDGE))
    pixels = gradient.load()
    top, bottom = (15, 161, 219), (24, 87, 187)
    for y in range(EDGE):
        for x in range(EDGE):
            t = min(1, max(0, (x + y) / (2 * (EDGE - 1))))
            pixels[x, y] = tuple(round(top[i]*(1-t) + bottom[i]*t) for i in range(3)) + (255,)
    gradient.putalpha(mask)
    # A restrained inset edge keeps the tile distinct on both light and dark surfaces.
    edge = Image.new("RGBA", (EDGE, EDGE))
    ImageDraw.Draw(edge).rounded_rectangle((9*SCALE, 9*SCALE, 247*SCALE-1, 247*SCALE-1),
                           51*SCALE, outline=(255,255,255,45), width=SCALE)
    gradient = Image.alpha_composite(gradient, edge)
    draw = ImageDraw.Draw(gradient)
    for turns in range(4):
        draw.polygon(blade_polygon(turns), fill=(255,255,255,255))
    draw.ellipse((109*SCALE,109*SCALE,147*SCALE,147*SCALE), fill=(255,255,255,255))
    draw.ellipse((122*SCALE,122*SCALE,134*SCALE,134*SCALE), fill=(22,113,198,255))
    return gradient


def svg():
    path = "M120 104 " + " ".join("C" + " ".join(f"{x} {y}" for x,y in segment)
                                    for segment in CURVES) + " Z"
    blades = "\n".join(f'  <path d="{path}" transform="rotate({angle} 128 128)" fill="#fff"/>'
                       for angle in (0, 90, 180, 270))
    return f'''<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256" role="img" aria-label="Surface Fan">
  <defs>
    <linearGradient id="tile" x1="0" y1="0" x2="1" y2="1">
      <stop stop-color="#0fa1db"/>
      <stop offset="1" stop-color="#1857bb"/>
    </linearGradient>
  </defs>
  <rect x="8" y="8" width="240" height="240" rx="52" fill="url(#tile)"/>
  <rect x="9" y="9" width="238" height="238" rx="51" fill="none" stroke="#fff" stroke-opacity=".176"/>
{blades}
  <circle cx="128" cy="128" r="19" fill="#fff"/>
  <circle cx="128" cy="128" r="6" fill="#1671c6"/>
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
