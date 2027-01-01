"""Draws the Domino Rush UI icon set (original art) and writes Assets/Resources/UiIcons/*.png.

Needs Python with Pillow + numpy + scipy and Microsoft Edge (used headless as the SVG renderer).
Run: python Tools~/make_ui_icons.py   (from unity/DominoRushTumble)
"""
import math, os, subprocess, sys, tempfile
import numpy as np
from PIL import Image
from scipy import ndimage

EDGE = os.environ.get("DOMINORUSH_EDGE", r"C:\Program Files (x86)\Microsoft\Edge\Application\msedge.exe")
OUT = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "Resources", "UiIcons")
SIZE, COLS = 256, 8
defs, seq = [], [0]

GOLD, GOLDL = ("#FFD84D", "#FFA70F"), "#C96A00"
VIO, VIOL = ("#A78BFF", "#6A3DF0"), "#4520B0"
CORAL, CORALL = ("#FF8A63", "#FF4524"), "#B92409"
MINT, MINTL = ("#4FE3B0", "#0FAE7C"), "#08775A"
BLUE, BLUEL = ("#6DB4FF", "#2468F2"), "#1743AE"
PINK, PINKL = ("#FF8DC0", "#F23D8B"), "#AE1C5C"
INK, INKL = ("#3B3570", "#1F1A45"), "#0E0B28"
IVORY, IVORYL = ("#FFFFFF", "#E9E6F5"), "#B9B3D6"
WOOD, WOODL = ("#D99A5B", "#A9652C"), "#74400F"
STEEL, STEELL = ("#DDE4F5", "#A3AFCF"), "#6E7AA0"

def grad(c):
    seq[0] += 1
    i = "g%d" % seq[0]
    defs.append('<linearGradient id="%s" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="%s"/><stop offset="1" stop-color="%s"/></linearGradient>' % (i, c[0], c[1]))
    return "url(#%s)" % i

def P(d, c, lip=None, depth=6, extra=""):
    """A chunky shape: its own darker lip below, then the lit face."""
    f = grad(c) if isinstance(c, tuple) else c
    s = ""
    if lip: s += '<path d="%s" fill="%s" stroke="%s" stroke-width="3" stroke-linejoin="round" transform="translate(0 %s)" %s/>' % (d, lip, lip, depth, extra)
    return s + '<path d="%s" fill="%s" stroke="%s" stroke-width="3" stroke-linejoin="round" %s/>' % (d, f, f if not isinstance(c, tuple) else c[1] if False else f, extra)

def rr(x, y, w, h, r): return "M%g %gh%ga%g %g 0 0 1 %g %gv%ga%g %g 0 0 1 %g %gh%ga%g %g 0 0 1 %g %gv%ga%g %g 0 0 1 %g %gz" % (x+r, y, w-2*r, r, r, r, r, h-2*r, r, r, -r, r, -(w-2*r), r, r, -r, -r, -(h-2*r), r, r, r, -r)
def ci(x, y, r, ry=None):
    ry = ry or r
    return "M%g %ga%g %g 0 1 0 %g 0a%g %g 0 1 0 %g 0z" % (x-r, y, r, ry, 2*r, r, ry, -2*r)
def poly(pts): return "M" + "L".join("%g %g" % p for p in pts) + "z"
def star(cx, cy, R, r, n=5): return poly([(cx+(R if i%2==0 else r)*math.sin(math.pi*i/n), cy-(R if i%2==0 else r)*math.cos(math.pi*i/n)) for i in range(2*n)])
def F(d, c, o=1, extra=""): return '<path d="%s" fill="%s" opacity="%g" %s/>' % (d, grad(c) if isinstance(c, tuple) else c, o, extra)
def S(d, c, w, o=1, extra=""): return '<path d="%s" fill="none" stroke="%s" stroke-width="%g" stroke-linecap="round" stroke-linejoin="round" opacity="%g" %s/>' % (d, c, w, o, extra)
def G(s, t): return '<g transform="%s">%s</g>' % (t, s)
W = "#fff"

def coin(x=50, y=48, r=36):
    k = r/36
    return P(ci(x, y, r), GOLD, GOLDL, 7*k) + S(ci(x, y, r-8*k), "#F08C00", 3*k, .75) + F(rr(x-9*k, y-15*k, 18*k, 30*k, 4*k), "#E07F00") + F(rr(x-9*k, y-17*k, 18*k, 30*k, 4*k), "#FFF3C4") + S("M%g %gh%g" % (x-6*k, y-2*k, 12*k), "#E9A23B", 2*k) + F(ci(x, y-9.5*k, 2.8*k), "#E07F00") + F(ci(x, y+5.5*k, 2.8*k), "#E07F00") + S("M%g %gA%g %g 0 0 1 %g %g" % (x-r+6*k, y-8*k, r-4*k, r-4*k, x-9*k, y-r+6*k), W, 4*k, .75)
def domino(a=0, c=IVORY, lip=IVORYL, pip="#1F1A45", top=((-9, -9), (9, 9)), bot=((-9, -9), (9, 9), (0, 0)), s=1.0, x=50, y=48):
    b = P(rr(-22, -38, 44, 76, 11), c, lip, 7) + S("M-14 0h28", pip, 2.5, .35)
    for px, py in top: b += F(ci(px, -19+py, 5), pip)
    for px, py in bot: b += F(ci(px, 19+py, 5), pip)
    return G(b, "translate(%g %g) rotate(%g) scale(%g)" % (x, y, a, s))
def card(a=0, c=VIO, lip=VIOL, s=1.0, x=50, y=48, art=None):
    b = P(rr(-25, -35, 50, 70, 10), c, lip, 6) + S(rr(-19, -29, 38, 58, 6), W, 2.5, .45) + (art or F(star(0, 1, 15, 7), "#FFE27A"))
    return G(b, "translate(%g %g) rotate(%g) scale(%g)" % (x, y, a, s))
SH = "M50 10L82 20V46C82 66 68 80 50 88C32 80 18 66 18 46V20Z"
def shield(c=BLUE, lip=BLUEL): return P(SH, c, lip, 5) + F("M50 10L82 20V46C82 66 68 80 50 88Z", "#0B2C8F", .18) + S("M35 47L46 58L66 36", W, 8)
def gem(): return P("M28 18H72L90 42L50 86L10 42Z", PINK, PINKL, 5) + F("M28 18L34 42L50 18Z", W, .45) + F("M50 18L66 42L72 18Z", W, .2) + F("M10 42H34L50 86Z", W, .16) + F("M66 42H90L50 86Z", "#8A0E47", .28) + S("M10 42H90", W, 2, .5)
def chest(c=CORAL, lip=CORALL, full=True):
    s = ""
    if full: s += coin(34, 34, 14) + coin(52, 28, 16) + coin(69, 35, 13)
    return s + P(rr(12, 44, 76, 38, 9), c, lip, 7) + P("M12 48C12 38 18 36 24 36H76C82 36 88 38 88 48V52H12Z" if not full else rr(9, 42, 82, 13, 6), (c[0], c[0])) + F(rr(23, 44, 9, 38, 2), "#FFC93C") + F(rr(68, 44, 9, 38, 2), "#FFC93C") + P(rr(41, 48, 18, 20, 6), GOLD, GOLDL, 3) + F(ci(50, 57, 3.4), "#7A3E00")
def gift(): return P(rr(16, 44, 68, 40, 8), PINK, PINKL, 6) + P(rr(11, 32, 78, 17, 7), ("#FFA9D0", "#FA5C9E"), None) + F(rr(43, 32, 14, 52, 1), "#FFD84D") + S("M50 31C38 8 20 18 30 28C36 33 44 32 50 31C62 8 80 18 70 28C64 33 56 32 50 31", "#FFC02B", 7)
def flag(c): return F(c, W)
def bell(c=GOLD, lip=GOLDL): return F(ci(50, 80, 9), lip) + P("M50 14C32 14 27 30 27 46C27 60 20 64 18 72H82C80 64 73 60 73 46C73 30 68 14 50 14Z", c, lip, 5) + F(ci(50, 12, 6), lip) + S("M36 34C37 28 40 24 45 23", W, 5, .7)
def key(): return S("M44 56L74 26M64 36L74 46M71 29L80 38", GOLDL, 11, 1, 'transform="translate(0 5)"') + S("M44 56L74 26M64 36L74 46M71 29L80 38", "#FFB81F", 11) + S(ci(32, 66, 14), GOLDL, 11, 1, 'transform="translate(0 5)"') + S(ci(32, 66, 14), "#FFC93C", 11)
def lantern(c=CORAL, lip=CORALL): return S("M36 22C36 6 64 6 64 22", lip, 6) + P(rr(28, 20, 44, 10, 4), INK, INKL, 0) + P("M32 32H68L74 72H26Z", ("#FFF2B0", "#FFC63B"), None) + F(ci(50, 54, 11, 15), W, .8) + S("M32 32L26 72M68 32L74 72M50 32V72", INK[1], 4) + P(rr(22, 72, 56, 11, 5), INK, INKL, 4)
def compass(): return P(ci(50, 48, 38), GOLD, GOLDL, 6) + F(ci(50, 48, 29), W) + F(poly([(50, 24), (59, 48), (41, 48)]), "#FF4524", 1, 'transform="rotate(35 50 48)"') + F(poly([(50, 72), (59, 48), (41, 48)]), "#2A2458", 1, 'transform="rotate(35 50 48)"') + F(ci(50, 48, 4), "#FFC93C")
def mapicon(): return P("M12 26L37 16L63 26L88 16V72L63 82L37 72L12 82Z", ("#FFF6DC", "#F6DDA6"), "#C99C55", 5) + F("M37 16L63 26V82L37 72Z", "#D9B06C", .35) + S("M22 62C32 50 40 62 50 50S66 44 72 36", "#FF4524", 4.5, 1, 'stroke-dasharray="1 9"') + S("M69 30L79 40M79 30L69 40", "#FF4524", 5)
def book(c, lip, art): return P(rr(16, 14, 68, 68, 10), c, lip, 6) + F(rr(16, 14, 13, 68, 5), "#000", .2) + art
def cart(): return P("M20 40H80V78A8 8 0 0 1 72 86H28A8 8 0 0 1 20 78Z", ("#FFFFFF", "#E4E0F5"), "#B9B3D6", 4) + F(rr(30, 54, 18, 20, 4), "#6DB4FF") + F(rr(55, 54, 16, 32, 3), "#FF6A45") + "".join(P("M%g 18H%gV40A9 9 0 0 1 %g 40Z" % (12+i*15.2, 27.2+i*15.2, 12+i*15.2), (CORAL if i%2==0 else ("#FFFFFF", "#F1EEFA")), None) for i in range(5))
def person(x, y, s, c, lip): return G(P(ci(0, -16, 13), c, None) + P("M-24 26C-24 6 -12 2 0 2S24 6 24 26Z", c, lip, 4), "translate(%g %g) scale(%g)" % (x, y, s))
def sword(a, lip=STEELL): return G(P("M-6 14V-34L0 -43L6 -34V14Z", STEEL, None) + F("M0 -43L6 -34V14H0Z", "#6E7AA0", .5) + P(rr(-16, 13, 32, 8, 4), GOLD, None) + F(rr(-4.5, 21, 9, 18, 3), "#74400F") + F(ci(0, 41, 6), "#FFB81F"), "translate(50 50) rotate(%g)" % a)
def trophy(): return S("M27 24H14C12 42 22 50 32 50M73 24H86C88 42 78 50 68 50", "#F08C00", 7) + P("M26 14H74V36C74 54 64 62 50 62S26 54 26 36Z", GOLD, None) + F("M50 14H74V36C74 54 64 62 50 62Z", "#E07F00", .3) + F(rr(44, 60, 12, 14, 2), "#E07F00") + P(rr(29, 73, 42, 13, 5), INK, INKL, 3) + F(star(50, 37, 12, 5.5), W, .95)
def crown(): return P("M14 74L10 28L32 46L50 18L68 46L90 28L86 74Z", GOLD, GOLDL, 6) + F(ci(50, 60, 6), "#F23D8B") + F(ci(29, 62, 4.5), "#2468F2") + F(ci(71, 62, 4.5), "#2468F2") + F(ci(10, 27, 5)+ci(90, 27, 5)+ci(50, 16, 5.5), "#FFE27A")
def flame(): return P("M52 8C56 24 78 34 78 58C78 76 66 88 50 88S22 76 22 58C22 46 30 40 33 28C40 32 43 37 44 42C50 34 54 22 52 8Z", ("#FFB03A", "#FF4524"), None) + F("M51 46C54 56 64 60 64 70C64 79 58 84 50 84S36 79 36 70C36 60 47 58 51 46Z", ("#FFF3A6", "#FFC02B"))
def ticket(): return P("M12 26H88V41A9 9 0 0 0 88 59V74H12V59A9 9 0 0 0 12 41Z", BLUE, BLUEL, 6) + S("M66 32V69", W, 3.5, .6, 'stroke-dasharray="1 9"') + F(star(39, 51, 17, 8), "#FFD84D")
def calendar(): return P(rr(14, 20, 72, 64, 11), IVORY, IVORYL, 5) + P("M14 42V31A11 11 0 0 1 25 20H75A11 11 0 0 1 86 31V42Z", PINK, None) + S("M33 12V26M67 12V26", INK[1], 7) + F(star(50, 62, 16, 7.5), "#FFB81F")
def clip(): return P(rr(18, 16, 64, 70, 11), MINT, MINTL, 5) + F(rr(26, 27, 48, 52, 6), W) + P(rr(36, 9, 28, 15, 6), INK, None) + S("M33 41L37 45L44 37M33 60L37 64L44 56", "#0FAE7C", 5) + S("M52 41H66M52 60H66", "#C9C4E0", 5)
def podium(): return P(rr(12, 52, 26, 32, 5), STEEL, STEELL, 4) + P(rr(62, 60, 26, 24, 5), WOOD, WOODL, 4) + P(rr(36, 36, 28, 48, 5), GOLD, GOLDL, 4) + F(star(50, 20, 14, 6.5), "#FF4524") + S("M50 50V70M46 53L50 50", W, 5)
def globe(): return P(ci(50, 48, 38), ("#7CD0FF", "#2B7BF0"), BLUEL, 5) + F("M24 24C34 14 48 16 50 26S36 36 38 46S22 56 14 46C14 38 18 30 24 24Z", "#3FD79B") + F("M58 46C70 40 84 44 87 54C84 70 74 80 62 84C54 74 66 66 58 60S52 50 58 46Z", "#22BE82") + S("M22 30C28 21 36 16 44 14", W, 4, .6)
def bulb(): return P("M50 10C31 10 20 24 20 39C20 53 32 58 34 70H66C68 58 80 53 80 39C80 24 69 10 50 10Z", ("#FFE98A", "#FFB81F"), None) + F(rr(35, 71, 30, 7, 3), "#6E7AA0") + F(rr(39, 80, 22, 8, 4), "#3B3570") + S("M31 38C32 28 38 22 46 21", W, 5, .8) + S("M42 44L50 52L58 44M50 52V69", "#C96A00", 4)
def gear(c, hole):
    pts = []
    for i in range(8):
        for da, R in ((-15, 30), (-10, 41), (10, 41), (15, 30)):
            a = math.radians(i*45+da); pts.append((50+R*math.sin(a), 49-R*math.cos(a)))
    return poly(pts), ci(50, 49, 13)
def gearc(): g, h = gear(0, 0); return P(g, STEEL, STEELL, 5) + P(h, INK, None)
# Rocco the raccoon
def rocco(): return P("M20 34L16 10L38 20Z", ("#8D88B0", "#605A86"), None) + P("M80 34L84 10L62 20Z", ("#8D88B0", "#605A86"), None) + F("M23 28L21 17L31 21Z", "#FF9BB9") + F("M77 28L79 17L69 21Z", "#FF9BB9") + P("M50 15C70 15 86 30 86 50C86 72 68 86 50 86S14 72 14 50C14 30 30 15 50 15Z", ("#B9B5D3", "#8E88B4"), "#5C5684", 4) + F("M14 52C22 38 38 36 48 46C48 60 38 68 28 66C19 64 14 58 14 52ZM86 52C78 38 62 36 52 46C52 60 62 68 72 66C81 64 86 58 86 52Z", "#2A2458") + F("M50 20C46 30 45 40 45 50H55C55 40 54 30 50 20Z", W, .85) + F(ci(50, 69, 17, 14), W) + F(ci(35, 52, 8.5)+ci(65, 52, 8.5), W) + F(ci(37, 53, 5)+ci(63, 53, 5), "#15112F") + F(ci(39, 50.5, 1.9)+ci(65, 50.5, 1.9), W) + F("M42 61C46 58 54 58 58 61C58 66 53 69 50 69S42 66 42 61Z", "#15112F") + S("M43 74C46 78 54 78 57 74", "#15112F", 3.4)
def skin(): return rocco() + P("M16 34C16 16 34 6 50 6S84 16 84 34Z", ("#E8B36B", "#B9762F"), None) + P(rr(6, 30, 88, 10, 5), ("#D99A5B", "#A9652C"), WOODL, 2) + F(rr(20, 24, 60, 7, 2), "#FF4524")
def frame(): return P(rr(12, 10, 76, 76, 12), GOLD, GOLDL, 5) + F(rr(24, 22, 52, 52, 5), ("#A9DEFF", "#E8F7FF")) + F("M24 60C36 48 46 58 54 54S70 46 76 50V69A5 5 0 0 1 71 74H29A5 5 0 0 1 24 69Z", "#22BE82") + F(rr(41, 36, 18, 24, 2), W) + F(poly([(38, 38), (50, 26), (62, 38)]), "#FF4524") + F(rr(47, 48, 6, 12, 2), "#3B3570")
def pouch(): return coin(66, 26, 15) + P("M36 32H64C82 48 86 60 82 72C79 82 70 85 50 85S21 82 18 72C14 60 18 48 36 32Z", WOOD, WOODL, 4) + P(rr(31, 25, 38, 11, 5), ("#FFD84D", "#F5A21A"), None) + F(ci(50, 60, 13), "#FFC93C") + F(rr(46, 53, 8, 14, 2), W)
def bag(): return coin(28, 74, 13) + P("M38 26H62C82 40 88 56 84 70C81 82 72 86 52 86S25 82 22 70C18 56 20 40 38 26Z", MINT, MINTL, 4) + P("M34 12L42 18L50 11L58 18L66 12L62 28H38Z", MINT, None) + P(rr(33, 24, 34, 9, 4), GOLD, None) + coin(53, 57, 15) + coin(78, 76, 13)
def refill(): return domino(-16, s=.72, x=32, y=50) + domino(6, CORAL, CORALL, W, s=.8, x=54, y=46) + P("M76 48L60 72H71L66 92L88 64H77L82 48Z", GOLD, GOLDL, 3)
def ad(): return P(rr(10, 18, 80, 56, 12), INK, INKL, 6) + F(rr(17, 25, 66, 42, 6), ("#6DB4FF", "#2468F2")) + P("M42 33L63 46L42 59Z", IVORY, None) + F(rr(36, 82, 28, 6, 3), INKL)
def windmill(): return P("M36 86L42 42H58L64 86Z", IVORY, IVORYL, 2) + "".join(G(P("M-5 -8V-36H12V-8Z", CORAL if i%2 else GOLD, None), "translate(50 40) rotate(%d)" % (i*90+25)) for i in range(4)) + F(ci(50, 40, 7), INK[1])
def sunflower(): return "".join(G(P("M0 -18C-9 -26 -7 -38 0 -42C7 -38 9 -26 0 -18Z", ("#FFE05A", "#FFA70F"), None), "translate(50 48) rotate(%d)" % a) for a in range(0, 360, 30)) + P(ci(50, 48, 18), ("#9A5A24", "#5F3009"), None) + "".join(F(ci(50+8*math.cos(a), 48+8*math.sin(a), 2), "#E3A050") for a in [i*math.pi/3 for i in range(6)])
def millstone(): return P(ci(50, 48, 37), STEEL, STEELL, 7) + "".join(S("M50 34V17", "#7E8AAE", 4, 1, 'transform="rotate(%d 50 48)"' % a) for a in range(0, 360, 45)) + F(ci(50, 48, 10), INK[1])
def wheat(): return S("M50 88V30", "#C98A1B", 6) + "".join(G(P("M0 0C-9 -6 -9 -16 -2 -22C6 -16 6 -6 0 0Z", GOLD, None), "translate(%d %d) rotate(%d)" % (50+sx*4, y, sx*48)) for y in (72, 56, 40) for sx in (-1, 1)) + P("M50 34C41 26 43 14 50 8C57 14 59 26 50 34Z", GOLD, None)
def apple(): return S("M50 28C50 18 54 12 60 9", "#74400F", 6) + P("M54 20C62 8 76 10 80 12C78 24 66 28 54 24Z", MINT, None) + P("M50 30C40 22 16 24 16 50C16 72 32 88 42 86C47 85 53 85 58 86C68 88 84 72 84 50C84 24 60 22 50 30Z", ("#FF7A66", "#E3241C"), "#9C0E12", 3) + S("M27 48C27 40 31 35 37 34", W, 6, .65)
def crest(): return P(SH, VIO, VIOL, 5) + F("M22 23L50 14L78 23V38H22Z", "#FFD84D") + F(rr(36, 48, 28, 24, 2), W) + F(poly([(32, 50), (32, 42), (38, 42), (38, 46), (46, 46), (46, 42), (54, 42), (54, 46), (62, 46), (62, 42), (68, 42), (68, 50)]), W) + F(rr(45, 58, 10, 14, 4), "#4520B0")
def lens(): return P(ci(50, 48, 37), INK, INKL, 6) + F(ci(50, 48, 28), ("#D4F4FF", "#58B8FF")) + S(ci(50, 48, 18), W, 4, .8) + F(ci(50, 48, 9), "#FFF3A6") + S("M32 38C35 31 40 27 47 26", W, 5, .9)
def taffy(): return P("M28 48L8 32V64Z", PINK, PINKL, 3) + P("M72 48L92 32V64Z", PINK, PINKL, 3) + P(rr(24, 30, 52, 36, 16), ("#FFC3DE", "#FF6FAE"), PINKL, 5) + S("M40 32L34 64M54 31L48 65M67 34L62 63", W, 6, .85)
def pony(): return S("M54 6V92", "#F5A21A", 6) + P("M24 40C24 24 40 16 48 20L58 28L50 40C60 44 78 42 82 56V76H72V64C62 68 54 68 46 64V78H36V56C30 52 30 48 34 42L26 46Z", IVORY, IVORYL, 4) + F("M42 20C52 22 58 32 54 44C48 40 44 32 42 20Z", "#F23D8B") + F(rr(52, 42, 18, 12, 4), "#6A3DF0") + F(ci(38, 32, 2.6), "#15112F") + S("M82 56C90 60 90 70 86 78", "#F23D8B", 6)
def balloon(): return P("M50 8C70 8 82 22 82 38C82 54 64 62 58 70H42C36 62 18 54 18 38C18 22 30 8 50 8Z", CORAL, None) + F("M50 8C58 8 63 22 63 38C63 54 56 62 54 70H46C44 62 37 54 37 38C37 22 42 8 50 8Z", "#FFE27A") + S("M42 71L44 80M58 71L56 80", "#74400F", 3) + P(rr(40, 79, 20, 13, 4), WOOD, None)
def cane(): return S("M36 88V34C36 10 70 10 70 34V40", "#C9C4E0", 17, 1, 'transform="translate(0 4)"') + S("M36 88V34C36 10 70 10 70 34V40", W, 17) + S("M36 88V34C36 10 70 10 70 34V40", "#F22D3D", 17, 1, 'style="stroke-linecap:butt;stroke-dasharray:9 10"')
def sail(): return P("M54 8C74 24 82 44 82 62H54Z", PINK, None) + P("M46 16C32 30 22 46 20 62H46Z", IVORY, None) + S("M50 6V70", "#74400F", 5) + P("M12 68H88C84 82 76 88 66 88H34C24 88 16 82 12 68Z", BLUE, BLUEL, 0)
# Worlds: round vignettes
def scene(sky, ground, art, lip): return P(ci(50, 48, 40), sky, lip, 5) + '<g clip-path="url(#cw)">' + F("M0 66C24 54 44 70 62 62S92 58 100 62V100H0Z", ground) + art + "</g>"
def w1(): return scene(("#8ED8FF", "#D6F3FF"), "#37C26B", F(ci(72, 30, 9), "#FFD84D") + G(windmill(), "translate(14 16) scale(.66)"), MINTL)
def w2(): return scene(("#FFB6DA", "#FFE6F2"), "#38BDF8", P("M42 76L46 32H58L62 76Z", IVORY, None) + F("M45 46H59L60 56H44ZM43 66H61L62 76H42Z", "#F23D8B") + F(rr(45, 22, 14, 12, 3), "#FFD84D") + F(poly([(42, 23), (52, 13), (62, 23)]), "#F23D8B"), PINKL)
def w3(): return scene(("#5A3BC4", "#2D1A78"), "#221355", P("M30 78L38 34L48 78Z", ("#D9C2FF", "#8D5BFF"), None) + P("M44 80L56 20L70 80Z", ("#8DF0FF", "#2BA5F2"), None) + P("M64 80L74 46L82 80Z", ("#FFB0E2", "#F23DAB"), None), "#1C0F50")
def w4(): return scene(("#5DB6FF", "#CFEAFF"), "#FFFFFF", P("M26 50H74C72 64 60 74 50 76C40 74 28 64 26 50Z", WOOD, None) + P(rr(22, 42, 56, 12, 6), MINT, None) + F(ci(40, 34, 10)+ci(53, 29, 12)+ci(63, 36, 8), "#22BE82") + F(ci(47, 28, 3)+ci(60, 32, 3)+ci(38, 34, 3), "#FFD84D"), BLUEL)
def w5():
    g, h = gear(0, 0); return scene(("#FFD27A", "#FFF0CF"), "#E5674A", G(P(g, STEEL, None) + F(h, "#3B3570"), "translate(8 6) scale(.62)") + P(rr(48, 48, 26, 26, 5), CORAL, None) + F(star(61, 61, 9, 4), W) + P(rr(26, 58, 20, 18, 4), BLUE, None), CORALL)
def w6(): return scene(("#2C2A72", "#5C4BB8"), "#1E1850", F(ci(64, 32, 15), ("#FFF6C9", "#FFD84D")) + S("M26 48H60M30 56H56M32 48V80M54 48V80", "#FF4524", 6) + F(star(28, 28, 5, 2)+star(42, 20, 3.5, 1.5), W) + F(ci(74, 58, 6, 7), "#FF6A45"), "#120E38")

COLOR = dict(coin=lambda: coin(), gem=gem, shield=shield, card=lambda: card(-7), push=lambda: domino(-9, CORAL, CORALL, W, s=1.1), chest=chest, gift=gift,
  raid=lambda: sword(-42)+sword(42), album=lambda: card(-18, PINK, PINKL, .84, 36, 48)+card(9, VIO, VIOL, .9, 60, 48), quests=clip, events=calendar, **{"pass": ticket}, shop=cart,
  guild=lambda: person(28, 50, .82, BLUE, BLUEL)+person(72, 50, .82, MINT, MINTL)+person(50, 54, 1.08, CORAL, CORALL), league=podium, trophy=trophy, crown=crown, world=globe, how=bulb, settings=gearc, rocco=rocco, flame=flame,
  build=lambda: domino(-26, CORAL, CORALL, W, s=.74, x=24, y=54)+domino(-10, GOLD, GOLDL, "#7A3E00", s=.8, x=48, y=50)+domino(4, s=.86, x=74, y=46), refill=refill, skin=skin, frame=frame, pouch=pouch, bag=bag, chestbig=lambda: chest(VIO, VIOL), ad=ad, star=lambda: P(star(50, 50, 42, 20), GOLD, GOLDL, 5), dust=lambda: P(star(44, 54, 32, 11, 4), VIO, None)+P(star(76, 26, 16, 6, 4), PINK, None)+P(star(76, 76, 11, 4, 4), GOLD, None),
  card0=sunflower, card1=millstone, card2=windmill, card3=wheat, card4=bell, card5=apple, card6=key, card7=crest, card8=compass, card9=lens, card10=taffy, card11=lantern, card12=pony, card13=balloon, card14=lambda: bell(BLUE, BLUEL), card15=cane, card16=sail, card17=mapicon,
  world0=w1, world1=w2, world2=w3, world3=w4, world4=w5, world5=w6)
def gg(): g, h = gear(0, 0); return '<path d="%s%s" fill="#fff" fill-rule="evenodd" stroke="#fff" stroke-width="4" stroke-linejoin="round"/>' % (g, h)
GLYPH = dict(close=lambda: S("M26 26L74 74M74 26L26 74", W, 14), check=lambda: S("M20 52L41 73L80 30", W, 15), lock=lambda: S("M32 46V32C32 10 68 10 68 32V46", W, 11)+F(rr(20, 44, 60, 44, 11), W), back=lambda: S("M60 20L30 50L60 80", W, 14), next=lambda: S("M40 20L70 50L40 80", W, 14),
  more=lambda: F(rr(16, 16, 29, 29, 9)+rr(55, 16, 29, 29, 9)+rr(16, 55, 29, 29, 9)+rr(55, 55, 29, 29, 9), W), gear=gg, plus=lambda: S("M50 22V78M22 50H78", W, 14), minus=lambda: S("M22 50H78", W, 14), retry=lambda: S("M76 34A32 32 0 1 0 82 56", W, 12)+F("M84 14V42H56Z", W, 1, 'stroke="#fff" stroke-width="5" stroke-linejoin="round"'), skip=lambda: F("M18 22L50 50L18 78ZM50 22L82 50L50 78Z", W, 1, 'stroke="#fff" stroke-width="8" stroke-linejoin="round"'),
  bolt=lambda: F("M58 8L20 56H46L40 92L80 42H54Z", W, 1, 'stroke="#fff" stroke-width="6" stroke-linejoin="round"'), wand=lambda: S("M20 80L56 44", W, 12)+F(star(68, 32, 26, 9, 4)+star(30, 28, 12, 4, 4)+star(76, 74, 12, 4, 4), W), trash=lambda: S("M18 28H82M40 27V16H60V27", W, 9)+F("M26 38H74L70 88H30Z", W, 1, 'stroke="#fff" stroke-width="5" stroke-linejoin="round"'), book=lambda: '<path d="M50 26C40 16 24 16 12 18V78C24 76 40 76 50 86C60 76 76 76 88 78V18C76 16 60 16 50 26ZM46 34V72C38 67 28 66 20 67V27C30 26 40 28 46 34ZM54 34C60 28 70 26 80 27V67C72 66 62 67 54 72Z" fill="#fff" fill-rule="evenodd"/>', star=lambda: F(star(50, 53, 44, 20), W, 1, 'stroke="#fff" stroke-width="6" stroke-linejoin="round"'), clock=lambda: S(ci(50, 50, 36), W, 10)+S("M50 28V52L65 60", W, 9), warn=lambda: S("M50 24V56", W, 14)+F(ci(50, 78, 8), W))

def main():
    names = [(n, f) for n, f in COLOR.items()] + [("glyph_"+n, f) for n, f in GLYPH.items()]
    cells = []
    for i, (n, f) in enumerate(names):
        cells.append('<svg x="%d" y="%d" width="%d" height="%d" viewBox="-3 -3 106 106">%s</svg>' % (i%COLS*SIZE, i//COLS*SIZE, SIZE, SIZE, f()))
    rows = (len(names)+COLS-1)//COLS
    svg = '<svg xmlns="http://www.w3.org/2000/svg" width="%d" height="%d"><defs><clipPath id="cw"><path d="%s"/></clipPath>%s</defs>%s</svg>' % (COLS*SIZE, rows*SIZE, ci(50, 48, 40), "".join(defs), "".join(cells))
    with tempfile.TemporaryDirectory(ignore_cleanup_errors=True) as t:
        page, shot = os.path.join(t, "i.html"), os.path.join(t, "i.png")
        open(page, "w", encoding="utf-8").write('<body style="margin:0;background:transparent">'+svg)
        subprocess.run([EDGE, "--headless", "--disable-gpu", "--user-data-dir="+os.path.join(t, "p"), "--default-background-color=00000000", "--hide-scrollbars", "--window-size=%d,%d" % (COLS*SIZE, rows*SIZE), "--screenshot="+shot, "file:///"+page.replace("\\", "/")], check=True, capture_output=True, timeout=50)
        sheet = np.array(Image.open(shot).convert("RGBA"))
    os.makedirs(OUT, exist_ok=True)
    for i, (n, _) in enumerate(names):
        a = sheet[i//COLS*SIZE:(i//COLS+1)*SIZE, i%COLS*SIZE:(i%COLS+1)*SIZE].copy()
        assert a[..., 3].any(), n + " rendered empty"
        # Bleed edge colour into transparent pixels so mipmaps do not darken the outline.
        idx = ndimage.distance_transform_edt(a[..., 3] < 128, return_distances=False, return_indices=True)
        hole = a[..., 3] == 0
        a[..., :3][hole] = a[..., :3][tuple(idx)][hole]
        Image.fromarray(a).save(os.path.join(OUT, n+".png"), optimize=True)
    if len(sys.argv) > 1:
        bg = Image.new("RGBA", (COLS*SIZE, rows*SIZE), (150, 160, 200, 255)); bg.alpha_composite(Image.fromarray(sheet)); bg.convert("RGB").save(sys.argv[1])
    print(len(names), "icons")
main()
