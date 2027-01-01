"""Draws the four element signs (original art) and writes them in two forms:
Assets/Resources/ElementSigns.png  distance field, one sign per channel (R earth, G air, B fire, A water), carved into the stones
Assets/Resources/UiIcons/sign_*.png  white glyphs for the screen and the effects

Needs Python with Pillow + numpy + scipy and Microsoft Edge (used headless as the SVG renderer).
Run: python Tools~/make_element_signs.py   (from unity/DominoRushTumble)
"""
import os, subprocess, tempfile
import numpy as np
from PIL import Image
from scipy import ndimage

EDGE = os.environ.get("DOMINORUSH_EDGE", r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe")
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Resources")
BIG, SMALL = 1024, 256
REACH = 24  # distance, in small pixels, that maps to the full range of a channel

def line(d, w=9.5): return '<path d="%s" fill="none" stroke="#fff" stroke-width="%g" stroke-linecap="round" stroke-linejoin="round"/>' % (d, w)
SIGNS = dict(
    earth=line("M9 72L37 22L54 52L63 38L91 72Z") + line("M24 90H76"),
    air=line("M10 39H42C60 39 61 11 44 11C35 11 31 19 35 25") + line("M10 57H75C95 57 95 29 77 29C68 29 64 37 68 43") + line("M10 74H50C67 74 66 93 53 92C46 91 43 86 45 82"),
    fire=line("M53 9C55 27 81 37 81 63C81 80 68 92 50 92C32 92 19 80 19 63C19 51 26 43 31 34C34 42 38 45 42 45C41 31 43 19 53 9Z") + line("M50 75C42 75 39 69 41 63C44 57 50 56 51 50C59 56 62 62 60 68C58 73 55 75 50 75Z", 5),
    water=line("M50 8C63 26 81 42 81 62C81 80 68 92 50 92C32 92 19 80 19 62C19 42 37 26 50 8Z") + line("M34 59C39 52 45 52 50 58S61 65 66 58", 8) + line("M40 76C44 72 47 72 50 75S57 78 60 75", 7))

def main():
    svg = '<svg xmlns="http://www.w3.org/2000/svg" width="%d" height="%d">' % (2 * BIG, 2 * BIG)
    for i, art in enumerate(SIGNS.values()):
        svg += '<svg x="%d" y="%d" width="%d" height="%d" viewBox="-4 -4 108 108">%s</svg>' % (i % 2 * BIG, i // 2 * BIG, BIG, BIG, art)
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as t:
        page, shot = os.path.join(t, "s.html"), os.path.join(t, "s.png")
        open(page, "w", encoding="utf-8").write('<body style="margin:0;background:#000">' + svg + "</svg>")
        subprocess.run([EDGE, "--headless", "--disable-gpu", "--user-data-dir=" + os.path.join(t, "p"), "--hide-scrollbars", "--window-size=%d,%d" % (2 * BIG, 2 * BIG), "--screenshot=" + shot, "file:///" + page.replace("\\", "/")], check=True, timeout=60)
        sheet = np.array(Image.open(shot).convert("L"))
    field = np.zeros((SMALL, SMALL, 4), np.uint8)
    for i, name in enumerate(SIGNS):
        cell = sheet[i // 2 * BIG:(i // 2 + 1) * BIG, i % 2 * BIG:(i % 2 + 1) * BIG]
        assert cell.max() > 200, name + " rendered empty"
        inside = cell > 127
        signed = (ndimage.distance_transform_edt(inside) - ndimage.distance_transform_edt(~inside)) * SMALL / BIG
        k = BIG // SMALL
        signed = signed.reshape(SMALL, k, SMALL, k).mean(axis=(1, 3))
        field[..., i] = np.clip(127.5 + signed / REACH * 127.5, 0, 255).round()
        alpha = Image.fromarray(cell).resize((SMALL, SMALL), Image.LANCZOS)
        glyph = Image.new("RGBA", (SMALL, SMALL), (255, 255, 255, 0))
        glyph.putalpha(alpha)
        glyph.save(os.path.join(OUT, "UiIcons", "sign_%s.png" % name), optimize=True)
    Image.fromarray(field, "RGBA").save(os.path.join(OUT, "ElementSigns.png"))
    print("4 signs")
main()
