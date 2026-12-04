"""Draws the pictures of the Jewels sample game: six gems that differ in shape as well as in colour, a board cell, a
selection frame and a white pixel. Plain Python, no libraries; the PNG files go into Assets/Game/Source/jewels.atlas.

    python3 tools/jewels_art.py
"""
import math
import os
import struct
import zlib

OUT = os.path.join(os.path.dirname(os.path.dirname(os.path.abspath(__file__))), "Assets/Game/Source/jewels.atlas")
SIDE = 64
SAMPLES = 3


def polygon(corners, radius, turn=0.0):
    return [(radius * math.cos(turn + math.tau * i / corners), radius * math.sin(turn + math.tau * i / corners))
            for i in range(corners)]


def star(points, outer, inner):
    return [((outer if i % 2 == 0 else inner) * math.cos(math.pi / 2 + math.pi * i / points),
             (outer if i % 2 == 0 else inner) * math.sin(math.pi / 2 + math.pi * i / points)) for i in range(points * 2)]


def inside(shape, x, y):
    found = False
    for i, (ax, ay) in enumerate(shape):
        bx, by = shape[i - 1]
        if (ay > y) != (by > y) and x < (bx - ax) * (y - ay) / (by - ay) + ax:
            found = not found
    return found


GEMS = [
    ("ruby", (226, 54, 74), polygon(4, 0.92)),
    ("amber", (247, 160, 38), polygon(3, 0.96, math.pi / 2)),
    ("topaz", (240, 216, 62), star(5, 0.95, 0.52)),
    ("emerald", (46, 184, 106), polygon(4, 0.98, math.pi / 4)),
    ("sapphire", (56, 126, 232), polygon(24, 0.82)),
    ("amethyst", (160, 90, 214), polygon(6, 0.9)),
]


def shade(colour, factor):
    if factor <= 1:
        return tuple(int(c * factor) for c in colour)
    return tuple(int(c + (255 - c) * (factor - 1)) for c in colour)


def gem(colour, shape):
    inner = [(x * 0.58, y * 0.58) for x, y in shape]

    def at(x, y):
        if not inside(shape, x, y):
            return None
        # Lit from the top left: a bright face, darker edges below and to the right, and a glint.
        light = (y - x) * 0.22
        if math.hypot(x + 0.22, y - 0.24) < 0.11:
            return shade(colour, 1.85) + (255,)
        if inside(inner, x, y):
            return shade(colour, 1.18 + light * 0.8) + (255,)
        return shade(colour, 0.82 + light) + (255,)

    return at


def rounded(x, y, half, radius):
    dx, dy = max(abs(x) - (half - radius), 0), max(abs(y) - (half - radius), 0)
    return math.hypot(dx, dy) <= radius


def cell(x, y):
    return (255, 255, 255, 26) if rounded(x, y, 0.95, 0.28) else None


def frame(x, y):
    return (255, 236, 160, 255) if rounded(x, y, 0.99, 0.3) and not rounded(x, y, 0.84, 0.18) else None


def png(path, side, at):
    rows = bytearray()
    for row in range(side):
        rows.append(0)
        for column in range(side):
            total = [0, 0, 0, 0]
            for i in range(SAMPLES):
                for j in range(SAMPLES):
                    x = (column + (i + 0.5) / SAMPLES) / side * 2 - 1
                    y = 1 - (row + (j + 0.5) / SAMPLES) / side * 2
                    colour = at(x, y)
                    if colour:
                        for c in range(3):
                            total[c] += colour[c] * colour[3]
                        total[3] += colour[3]
            alpha = total[3]
            rows.extend([total[c] // alpha if alpha else 0 for c in range(3)])
            rows.append(alpha // (SAMPLES * SAMPLES))

    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))

    with open(path, "wb") as out:
        out.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", side, side, 8, 6, 0, 0, 0))
                  + chunk(b"IDAT", zlib.compress(bytes(rows), 9)) + chunk(b"IEND", b""))


def main():
    os.makedirs(OUT, exist_ok=True)
    for name, colour, shape in GEMS:
        png(os.path.join(OUT, f"jewel-{name}.png"), SIDE, gem(colour, shape))
    png(os.path.join(OUT, "jewel-cell.png"), SIDE, cell)
    png(os.path.join(OUT, "jewel-frame.png"), SIDE, frame)
    png(os.path.join(OUT, "jewel-pixel.png"), 4, lambda x, y: (255, 255, 255, 255))


if __name__ == "__main__":
    main()
