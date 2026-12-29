"""
Generates UndeFATEable's icon (icon.png, 512x512).

Same panel language as the other GitHixy plugins - deep-navy glass and brass - so they read as siblings.
The subject: a two-coloured gemstone over the glowing edge of a FATE, and the brass "play" badge of the autopilots.

Run from the repository root:  python tools/make_icon.py
"""
from PIL import Image, ImageDraw, ImageFilter

INK_TOP = (0x1A, 0x24, 0x3A)
INK_BOTTOM = (0x05, 0x08, 0x0F)
GOLD = (0xD6, 0xB0, 0x68)
GOLD_BRIGHT = (0xF6, 0xDE, 0xA2)
LINE = (0x2C, 0x38, 0x4D)
EMBER = (0xF0, 0x6A, 0x4C)
EMBER_HOT = (0xFF, 0xC2, 0x8A)

# The gemstone's halves, lightest facet first.
WARM = [(0xFF, 0xB0, 0x9A), (0xF0, 0x6A, 0x4C), (0xB2, 0x36, 0x36)]
COLD = [(0xC6, 0xF0, 0xFF), (0x5C, 0xB4, 0xE6), (0x2A, 0x69, 0xA8)]

SS = 4
SIZE = 512
CORNER = 112


def S(v):
    return int(round(v * SS))


def layer():
    return Image.new('RGBA', (SIZE * SS, SIZE * SS), (0, 0, 0, 0))


def background():
    img = Image.new('RGBA', (SIZE * SS, SIZE * SS))
    d = ImageDraw.Draw(img)
    for y in range(SIZE * SS):
        t = y / (SIZE * SS - 1)
        d.line([(0, y), (SIZE * SS, y)], fill=tuple(int(a + (b - a) * t) for a, b in zip(INK_TOP, INK_BOTTOM)) + (255,))
    glow = layer()
    ImageDraw.Draw(glow).ellipse([S(70), S(270), S(442), S(500)], fill=EMBER + (120,))
    img.alpha_composite(glow.filter(ImageFilter.GaussianBlur(S(50))))
    return img


def edge(img, front):
    """Half of the FATE's circle, seen from above, with its light rising from it."""
    cx, cy, rx, ry = 256, 374, 182, 62
    start, end = (0, 180) if front else (180, 360)
    height = 64
    for up in range(0, height, 2):
        wall = layer()
        alpha = int((46 if front else 34) * (1 - up / height) ** 1.6)
        ImageDraw.Draw(wall).arc([S(cx - rx), S(cy - ry - up), S(cx + rx), S(cy + ry - up)], start, end, fill=EMBER + (alpha,), width=S(7))
        img.alpha_composite(wall)
    ring = layer()
    ImageDraw.Draw(ring).arc([S(cx - rx), S(cy - ry), S(cx + rx), S(cy + ry)], start, end, fill=EMBER_HOT + (255,), width=S(9))
    img.alpha_composite(ring.filter(ImageFilter.GaussianBlur(S(9))))
    img.alpha_composite(ring)


def gemstone(img):
    cx, top, girdle, bottom, half, table = 256, 74, 158, 366, 112, 58
    halo = layer()
    outline = [(cx - table, top), (cx + table, top), (cx + half, girdle), (cx, bottom), (cx - half, girdle)]
    ImageDraw.Draw(halo).polygon([(S(x), S(y)) for x, y in outline], fill=(0xFF, 0xE6, 0xD8, 130))
    img.alpha_composite(halo.filter(ImageFilter.GaussianBlur(S(22))))
    gem = layer()
    d = ImageDraw.Draw(gem)
    for side, (light, mid, dark) in ((-1, WARM), (1, COLD)):
        inner = cx + side * 46
        facets = [
            ([(cx, top), (cx + side * table, top), (inner, girdle), (cx, girdle)], light),
            ([(cx + side * table, top), (cx + side * half, girdle), (inner, girdle)], mid),
            ([(cx, girdle), (inner, girdle), (cx, bottom)], mid),
            ([(inner, girdle), (cx + side * half, girdle), (cx, bottom)], dark),
        ]
        for points, colour in facets:
            d.polygon([(S(x), S(y)) for x, y in points], fill=colour + (255,))
    white = (0xFF, 0xFF, 0xFF, 150)
    for a, b in (((cx - half, girdle), (cx + half, girdle)), ((cx, top), (cx, bottom)), ((cx - table, top), (cx - 46, girdle)),
                 ((cx + table, top), (cx + 46, girdle)), ((cx - 46, girdle), (cx, bottom)), ((cx + 46, girdle), (cx, bottom))):
        d.line([(S(a[0]), S(a[1])), (S(b[0]), S(b[1]))], fill=white, width=S(2.5))
    pts = [(S(x), S(y)) for x, y in outline]
    d.line(pts + pts[:2], fill=(0xFF, 0xF6, 0xEE, 255), width=S(6), joint='curve')
    img.alpha_composite(gem)


def main():
    img = background()
    edge(img, front=False)
    gemstone(img)
    edge(img, front=True)

    # Autopilot badge.
    d = ImageDraw.Draw(img)
    d.ellipse([S(352), S(352), S(472), S(472)], fill=(0x13, 0x19, 0x26, 255), outline=GOLD + (255,), width=S(8))
    d.polygon([(S(396), S(380)), (S(396), S(444)), (S(448), S(412))], fill=GOLD_BRIGHT + (255,))

    # Rounded panel with a thin border.
    mask = Image.new('L', img.size, 0)
    ImageDraw.Draw(mask).rounded_rectangle([0, 0, SIZE * SS - 1, SIZE * SS - 1], S(CORNER), fill=255)
    out = Image.new('RGBA', img.size, (0, 0, 0, 0))
    out.paste(img, (0, 0), mask)
    ImageDraw.Draw(out).rounded_rectangle([S(3), S(3), SIZE * SS - S(4), SIZE * SS - S(4)], S(CORNER - 3), outline=LINE + (255,), width=S(5))
    out.resize((SIZE, SIZE), Image.LANCZOS).save('icon.png')


if __name__ == '__main__':
    main()
