"""Draws the Kestrel icon at any size (vector master of src/Kestrel/Assets/kestrel.png) and the Microsoft Store images,
so the Store always shows the same icon as the app.

    python -m pip install resvg-py pillow numpy
    python tools/make-store-art.py check             compares the vector with the app's own 256 px icon
    python tools/make-store-art.py store <folder>    images for Partner Center, named after the slot they go into
"""
import io
import math
import sys
from pathlib import Path
import numpy as np
from PIL import Image
import resvg_py

PNG = Path(__file__).parent.parent / "src/Kestrel/Assets/kestrel.png"


def plate(r: float = 123, exp: float = 3.0, steps: int = 720) -> str:
    """The family's plate: a superellipse, as on Dusk, Lupa and Sesame."""
    pts = []
    for i in range(steps):
        a = 2 * math.pi * i / steps
        co, si = math.cos(a), math.sin(a)
        pts.append((128 + r * math.copysign(abs(co) ** (2 / exp), co), 128.5 + r * math.copysign(abs(si) ** (2 / exp), si)))
    return "M" + " L".join(f"{x:.3f} {y:.3f}" for x, y in pts) + " Z"


WING = "M30.9 61.3 C57 70 84 92.5 114.8 111.2 L122 111 L122 128 L116.5 131 L115.6 140.9 Q80 135.5 54 115.4 Q62 112.6 71.4 112.6 Q50 88.5 30.9 61.3 Z"
BODY = "M117.6 153.8 C117.4 136 113 106 113 94.5 C113 83.5 119.5 76.6 128.1 76.6 C136.7 76.6 143.2 83.5 143.2 94.5 C143.2 106 138.8 136 138.6 153.8 Z"
TAIL = "M117.5 153.4 L138.6 153.4 L142.2 184.2 L113.9 184.2 Z"
BAND = "M112.4 184 L143.5 184 L144.9 197 L111.2 197 Z"
BIRD = f'<path d="{WING}"/><path d="{WING}" transform="translate(256.2 0) scale(-1 1)"/><path d="{BODY}"/><path d="{TAIL}"/><path d="{BAND}"/>'

DEFS = '''
<linearGradient id="bg" x1=".25" y1="0" x2=".75" y2="1"><stop offset="0" stop-color="#DC7238"/><stop offset=".5" stop-color="#9A4012"/><stop offset="1" stop-color="#642409"/></linearGradient>
<radialGradient id="hi" cx=".16" cy=".1" r=".62"><stop offset="0" stop-color="#fff" stop-opacity="0.21"/><stop offset="1" stop-color="#fff" stop-opacity="0"/></radialGradient>
<linearGradient id="edge" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="#fff" stop-opacity=".42"/><stop offset=".5" stop-color="#fff" stop-opacity=".06"/><stop offset="1" stop-color="#fff" stop-opacity=".22"/></linearGradient>
<linearGradient id="w" gradientUnits="userSpaceOnUse" x1="0" y1="61" x2="0" y2="141"><stop offset="0" stop-color="#FFFFFF"/><stop offset="1" stop-color="#EDE7DB"/></linearGradient>
<linearGradient id="b" gradientUnits="userSpaceOnUse" x1="0" y1="76" x2="0" y2="154"><stop offset="0" stop-color="#FFFFFF"/><stop offset="1" stop-color="#EDE6DB"/></linearGradient>
<linearGradient id="t" gradientUnits="userSpaceOnUse" x1="0" y1="153" x2="0" y2="197"><stop offset="0" stop-color="#FDFCFB"/><stop offset="1" stop-color="#EDE6DB"/></linearGradient>
<filter id="sh" x="-30%" y="-30%" width="160%" height="160%"><feGaussianBlur stdDeviation="5"/></filter>'''

ICON = f'''<path d="{plate()}" fill="url(#bg)"/><path d="{plate()}" fill="url(#hi)"/>
<path d="{plate(122.2)}" fill="none" stroke="url(#edge)" stroke-width="1.6"/>
<g fill="#2A0C00" opacity=".5" filter="url(#sh)" transform="translate(0 5)">{BIRD}</g>
<path d="{WING}" fill="url(#w)"/><path d="{WING}" fill="url(#w)" transform="translate(256.2 0) scale(-1 1)"/>
<path d="{BODY}" fill="url(#b)"/><path d="{TAIL}" fill="url(#t)"/><path d="{BAND}" fill="#FFB875"/>
<path d="M123.3 93.2 L132.8 93.2 L128.05 102.2 Z" fill="#FFB875"/>'''


def render(svg: str, w: int, h: int) -> Image.Image:
    return Image.open(io.BytesIO(bytes(resvg_py.svg_to_bytes(svg_string=svg, width=w, height=h)))).convert("RGBA")


def icon(n: int) -> Image.Image:
    return render(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 256 256"><defs>{DEFS}</defs>{ICON}</svg>', n, n)


def scene(w: int, h: int, size: float, cy: float) -> Image.Image:
    """The icon on the app's own ground: warm stone with the contour lines of its pages. No text: the Store forbids it."""
    cx, y0 = w / 2, h * cy
    rings = []
    for i in range(1, 15):
        r = size * .52 + i * size * .17
        pts = []
        for k in range(181):
            a = 2 * math.pi * k / 180
            rr = r * (1 + .055 * math.sin(3 * a + i * .33) + .035 * math.sin(5 * a - i * .21) + .03 * math.cos(2 * a + i * .12))
            pts.append(f"{cx + rr * math.cos(a) * 1.08:.1f} {y0 + rr * math.sin(a):.1f}")
        rings.append(f'<path d="M{" L".join(pts)} Z" fill="none" stroke="#E38652" stroke-opacity="{max(.05, .34 - i * .022):.3f}" stroke-width="{max(1.5, size / 260):.2f}"/>')
    s = size / 256
    return render(f'<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 {w} {h}"><defs>{DEFS}</defs><rect width="{w}" height="{h}" fill="#1C1917"/>'
                  f'{"".join(rings)}<g transform="translate({cx - size / 2} {y0 - size / 2}) scale({s})">{ICON}</g></svg>', w, h).convert("RGB")


def check() -> None:
    a, b = np.asarray(Image.open(PNG).convert("RGBA")).astype(float), np.asarray(icon(256)).astype(float)
    m = a[..., 3] > 250
    d = np.abs(a - b)[..., :3].mean(-1)
    print(f"mean difference {d[m].mean():.2f} of 255, 99th percentile {np.percentile(d[m], 99):.0f}")


def store(folder: str) -> None:
    out = Path(folder)
    out.mkdir(parents=True, exist_ok=True)
    scene(2160, 2160, 1180, .5).save(out / "1x1 Box art.png")
    scene(1440, 2160, 860, .46).save(out / "2x3 Poster art.png")
    scene(1920, 1080, 560, .5).save(out / "16x9 Super hero art.png")
    for n in (300, 150, 71):
        icon(n).save(out / f"1x1 App tile icon {n}x{n}.png")


if __name__ == "__main__":
    if sys.argv[1:2] == ["check"]:
        check()
    elif sys.argv[1:2] == ["store"] and len(sys.argv) == 3:
        store(sys.argv[2])
    else:
        sys.exit(__doc__)
