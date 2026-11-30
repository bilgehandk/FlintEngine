#!/usr/bin/env python3
"""Draws the pixel art of the Ember Run sample game from the text grids below (standard library only)."""
import os
import shutil
import struct
import zlib

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
ATLAS = os.path.join(ROOT, "Assets/Game/Source/arcade.atlas")
PALETTE = {
    ".": (0, 0, 0, 0), "k": (24, 20, 28, 255), "w": (255, 255, 255, 255), "o": (255, 140, 45, 255),
    "r": (214, 70, 40, 255), "y": (255, 214, 90, 255), "d": (190, 140, 40, 255), "g": (96, 200, 120, 255),
    "e": (50, 130, 90, 255), "s": (120, 118, 134, 255), "t": (84, 80, 100, 255), "f": (38, 36, 50, 255),
    "h": (46, 43, 60, 255),
}

HERO = """
................
......kkkk......
.....kyyyyk.....
....kyooooyk....
...kooooooook...
...kowwoowwok...
...kowkoowkok...
...kooooooook...
...korroorrok...
....korrrrok....
.....kooook.....
....krrrrrrk....
...krkrrrrkrk...
...kk.krrk.kk...
.....krk.krk....
.....kk...kk....
"""
HERO1 = """
................
................
......kkkk......
.....kyyyyk.....
....kyooooyk....
...kooooooook...
...kowwoowwok...
...kowkoowkok...
...kooooooook...
...korroorrok...
....korrrrok....
.....kooook.....
...kkrrrrrrkk...
...krkrrrrkrk...
.....krkkrk.....
.....kk..kk.....
"""
SLIME = """
................
................
................
................
................
......kkkk......
....kkggggkk....
...kggggggggk...
..kggwwggwwggk..
..kggwkggwkggk..
.kggggggggggggk.
.kggggkkkkggggk.
.kgggggggggggek.
.keggggggggggek.
..keeeeeeeeeek..
...kkkkkkkkkk...
"""
SLIME1 = """
................
................
................
................
................
................
................
.....kkkkkk.....
...kkggggggkk...
..kggwwggwwggk..
.kgggwkggwkgggk.
kgggggggggggggk.
kgggggkkkkggggek
keggggggggggggek
.keeeeeeeeeeeek.
..kkkkkkkkkkkk..
"""
BRICK = """
ssssssssssssssss
sttttttkstttttts
sttttttkstttttts
sttttttkstttttts
kkkkkkkkkkkkkkkk
tttkstttttttkstt
tttkstttttttkstt
tttkstttttttkstt
kkkkkkkkkkkkkkkk
sttttttkstttttts
sttttttkstttttts
sttttttkstttttts
kkkkkkkkkkkkkkkk
tttkstttttttkstt
tttkstttttttkstt
kkkkkkkkkkkkkkkk
"""
GROUND = """
hhhhhhhhhhhhhhhf
hffffffffffffffh
hffffffffffffffh
hffffffffffffffh
hfffffhfffffffff
hffffffffffffffh
hffffffffffffffh
hffffffffffffffh
hffffffffffffffh
hffffffffffffffh
hffffffffffhfffh
hffffffffffffffh
hffffffffffffffh
hffffffffffffffh
hffffffffffffffh
fhhhhhhhhhhhhhhf
"""


def coin(half_width):
    """A spinning coin: an ellipse that narrows from frame to frame."""
    rows = []
    for y in range(16):
        row = ""
        for x in range(16):
            dx, dy = (x - 7.5) / half_width, (y - 7.5) / 6.0
            d = dx * dx + dy * dy
            row += "." if d > 1 else "k" if d > 0.7 else "d" if dx > 0.2 else "y"
        rows.append(row)
    return "\n".join(rows)


def png(path, grid):
    rows = grid.strip("\n").split("\n")
    width = len(rows[0])
    assert all(len(row) == width for row in rows), path
    raw = b"".join(b"\0" + bytes(c for ch in row for c in PALETTE[ch]) for row in rows)

    def chunk(kind, data):
        return struct.pack(">I", len(data)) + kind + data + struct.pack(">I", zlib.crc32(kind + data))

    with open(path, "wb") as target:
        target.write(b"\x89PNG\r\n\x1a\n" + chunk(b"IHDR", struct.pack(">IIBBBBB", width, len(rows), 8, 6, 0, 0, 0))
                     + chunk(b"IDAT", zlib.compress(raw, 9)) + chunk(b"IEND", b""))


def main():
    os.makedirs(ATLAS, exist_ok=True)
    sprites = {"hero": HERO, "hero1": HERO1, "slime": SLIME, "slime1": SLIME1, "brick": BRICK, "ground": GROUND,
               "coin": coin(6.0), "coin1": coin(4.2), "coin2": coin(1.8), "coin3": coin(4.2),
               "pixel": "\n".join(["wwww"] * 4)}
    for name, grid in sprites.items():
        png(os.path.join(ATLAS, name + ".png"), grid)
    # The 5x7 font of the playground, under a name of this atlas.
    shutil.copyfile(os.path.join(ROOT, "Assets/Game/Source/playground.atlas/hudsheet.png"),
                    os.path.join(ATLAS, "glyphs.png"))
    with open(os.path.join(ATLAS, "atlas.json"), "w") as target:
        target.write('{ "pixelsPerUnit": 16, "padding": 2 }\n')


if __name__ == "__main__":
    main()
