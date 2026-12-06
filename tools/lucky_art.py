"""Draws the jokers and the signs of the Lucky Hands sample game in Blender (`blender --background --python
tools/lucky_art.py`, or through a Blender MCP "background" tool): ten joker cards the size of a playing card and six
small signs, flat shapes lit by emission only. The playing cards are those of tools/pisti_cards.py, copied from
Assets/Game/Source/pisti.atlas. Writes PNG files into Assets/Game/Source/lucky.atlas.

    FLINT_ART=joker-chipstack,sign-coin blender --background --python tools/lucky_art.py   # only these
"""
import math
import os
import shutil
import sys

import bpy

HERE = os.path.dirname(os.path.abspath(__file__))
sys.path.insert(0, HERE)
import pisti_cards as base  # noqa: E402  (the shapes and the lighting of the playing cards)

ROOT = os.environ.get("FLINT_ROOT") or os.path.dirname(HERE)
OUT = os.path.join(ROOT, "Assets/Game/Source/lucky.atlas")
PISTI = os.path.join(ROOT, "Assets/Game/Source/pisti.atlas")

GOLD = (236, 190, 64)
PLUM = (58, 30, 96)
PLUM_LIGHT = (104, 64, 156)
CREAM = base.CREAM
INK = base.INK
RED = base.RED
JOKERS = ["plainjoker", "chipstack", "pairlover", "heartbeat", "facecard", "doubledown", "finalhand", "thrifty", "oddlot", "evensteven"]
SIGNS = ["chip", "mult", "coin", "blind-small", "blind-big", "blind-boss"]


def joker_frame(accent):
    base.add_object("edge", base.rounded_rect(base.WIDTH, base.HEIGHT, 0.17), INK, 0.0)
    base.add_object("gold", base.rounded_rect(base.WIDTH - 0.09, base.HEIGHT - 0.09, 0.13), GOLD, 0.01)
    base.add_object("plum", base.rounded_rect(base.WIDTH - 0.24, base.HEIGHT - 0.24, 0.1), PLUM, 0.02)
    base.add_object("glow", base.polygon(base.disc(0.62)), PLUM_LIGHT, 0.03)
    base.add_object("badge", base.polygon(base.disc(0.5)), accent, 0.04)
    for sign in (1, -1):
        base.add_object("star", base.polygon([(0, 0.13), (0.04, 0.04), (0.13, 0), (0.04, -0.04), (0, -0.13), (-0.04, -0.04), (-0.13, 0), (-0.04, 0.04)]),
                        GOLD, 0.05, location=(0, sign * 0.93))


def triangle(a, b, c):
    return base.polygon([a, b, c])


def emblem(kind):
    z = 0.06
    if kind == "plainjoker":  # a jester's hat: three points with bells
        for x, tilt in ((-0.32, -0.5), (0, 0.0), (0.32, 0.5)):
            base.add_object("horn", triangle((-0.16, -0.1), (0.16, -0.1), (math.sin(tilt) * 0.5, 0.46)), RED if x else (40, 120, 200), z, location=(x, 0))
            base.add_object("bell", base.polygon(base.disc(0.07)), GOLD, z + 0.01, location=(x + math.sin(tilt) * 0.5, 0.46))
        base.add_object("band", base.rounded_rect(0.9, 0.17, 0.05), GOLD, z + 0.01, location=(0, -0.16))
    elif kind == "chipstack":  # four chips on each other
        for i in range(4):
            base.add_object("chip", base.rounded_rect(0.7, 0.2, 0.08), (40, 120, 200) if i % 2 else (230, 230, 240), z + i * 0.005, location=(0, -0.3 + i * 0.22))
            base.add_object("stripe", base.rounded_rect(0.16, 0.2, 0.0), RED, z + 0.03 + i * 0.005, location=(0, -0.3 + i * 0.22))
    elif kind == "pairlover":  # two cards leaning on each other
        base.add_object("a", base.rounded_rect(0.5, 0.7, 0.07), CREAM, z, location=(-0.17, 0), rotation=0.25)
        base.add_object("b", base.rounded_rect(0.5, 0.7, 0.07), CREAM, z + 0.02, location=(0.17, 0), rotation=-0.25)
        base.add_object("pip", base.suit_mesh("heart"), RED, z + 0.04, location=(0.17, 0.02), scale=0.3, rotation=-0.25)
        base.add_object("pip", base.suit_mesh("spade"), INK, z + 0.03, location=(-0.17, 0.02), scale=0.3, rotation=0.25)
    elif kind == "heartbeat":
        base.add_object("heart", base.suit_mesh("heart"), RED, z, scale=0.85)
        base.add_object("pulse", base.polygon([(-0.4, 0.02), (-0.15, 0.02), (-0.08, 0.2), (0.02, -0.18), (0.1, 0.02), (0.4, 0.02), (0.4, -0.02), (0.12, -0.02), (0.02, -0.3), (-0.09, 0.08), (-0.14, -0.02), (-0.4, -0.02)]), CREAM, z + 0.02)
    elif kind == "facecard":  # a crown
        base.add_object("crown", base.polygon([(-0.38, -0.22), (-0.38, 0.28), (-0.19, 0.04), (0, 0.34), (0.19, 0.04), (0.38, 0.28), (0.38, -0.22)]), GOLD, z)
        base.add_object("band", base.rounded_rect(0.8, 0.14, 0.04), (200, 150, 40), z + 0.01, location=(0, -0.3))
        for x in (-0.38, 0, 0.38):
            base.add_object("jewel", base.polygon(base.disc(0.06)), RED, z + 0.02, location=(x, -0.3))
    elif kind == "doubledown":
        base.label("x2", 0.9, CREAM, (0, 0), 0.0, z + 0.02)
    elif kind == "finalhand":  # an hourglass
        base.add_object("top", triangle((-0.34, 0.4), (0.34, 0.4), (0, 0)), CREAM, z)
        base.add_object("bottom", triangle((-0.34, -0.4), (0.34, -0.4), (0, 0)), (240, 200, 90), z)
        base.add_object("lid", base.rounded_rect(0.8, 0.07, 0.02), GOLD, z + 0.01, location=(0, 0.43))
        base.add_object("base", base.rounded_rect(0.8, 0.07, 0.02), GOLD, z + 0.01, location=(0, -0.43))
    elif kind == "thrifty":
        base.add_object("coin", base.polygon(base.disc(0.4)), GOLD, z)
        base.add_object("rim", base.polygon(base.disc(0.32)), (200, 150, 40), z + 0.01)
        base.label("$", 0.7, CREAM, (0, 0), 0.0, z + 0.03)
    elif kind == "oddlot":
        base.label("ODD", 0.55, CREAM, (0, 0.1), 0.0, z + 0.02)
        base.label("1 3 5", 0.3, GOLD, (0, -0.3), 0.0, z + 0.02)
    else:
        base.label("EVEN", 0.5, CREAM, (0, 0.1), 0.0, z + 0.02)
        base.label("2 4 6", 0.3, GOLD, (0, -0.3), 0.0, z + 0.02)


ACCENT = {"plainjoker": (180, 60, 90), "chipstack": (36, 90, 150), "pairlover": (160, 60, 110), "heartbeat": (150, 40, 60),
          "facecard": (120, 80, 30), "doubledown": (40, 110, 80), "finalhand": (90, 60, 140), "thrifty": (70, 120, 60),
          "oddlot": (50, 100, 130), "evensteven": (130, 90, 40)}


def sign(kind):
    if kind == "chip":
        base.add_object("edge", base.polygon(base.disc(0.55)), (20, 50, 110), 0.0)
        base.add_object("body", base.polygon(base.disc(0.48)), (40, 120, 200), 0.01)
        for i in range(8):
            a = i * math.pi / 4
            base.add_object("notch", base.rounded_rect(0.16, 0.2, 0.0), CREAM, 0.02, location=(0.43 * math.cos(a), 0.43 * math.sin(a)), rotation=a)
        base.add_object("core", base.polygon(base.disc(0.3)), (20, 50, 110), 0.03)
    elif kind == "mult":
        base.add_object("edge", base.polygon(base.disc(0.55)), (110, 20, 30), 0.0)
        base.add_object("body", base.polygon(base.disc(0.48)), RED, 0.01)
        base.label("x", 0.9, CREAM, (0, -0.04), 0.0, 0.03)
    elif kind == "coin":
        base.add_object("edge", base.polygon(base.disc(0.55)), (150, 100, 20), 0.0)
        base.add_object("body", base.polygon(base.disc(0.48)), GOLD, 0.01)
        base.label("$", 0.8, (150, 100, 20), (0, 0), 0.0, 0.03)
    else:
        color = {"blind-small": (60, 130, 200), "blind-big": (230, 150, 50), "blind-boss": (190, 40, 60)}[kind]
        base.add_object("edge", base.polygon(base.disc(0.55)), INK, 0.0)
        base.add_object("body", base.polygon(base.disc(0.47)), color, 0.01)
        count = {"blind-small": 1, "blind-big": 2, "blind-boss": 3}[kind]
        for i in range(count):
            x = (i - (count - 1) / 2) * 0.28
            base.add_object("pip", base.polygon(base.disc(0.09)), CREAM, 0.03, location=(x, 0))


def names():
    every = [f"joker-{j}" for j in JOKERS] + [f"sign-{s}" for s in SIGNS]
    wanted = os.environ.get("FLINT_ART")
    return [n for n in every if n in wanted.split(",")] if wanted else every


def draw(name):
    base.clear_cards()
    scene = bpy.context.scene
    if name.startswith("joker-"):
        kind = name[len("joker-"):]
        scene.render.resolution_x, scene.render.resolution_y = base.PIXELS
        scene.camera.data.ortho_scale = base.HEIGHT
        joker_frame(ACCENT[kind])
        emblem(kind)
    else:
        scene.render.resolution_x, scene.render.resolution_y = (64, 64)
        scene.camera.data.ortho_scale = 1.2
        sign(name[len("sign-"):])
    scene.render.filepath = os.path.join(OUT, name + ".png")
    bpy.ops.render.render(write_still=True)


def main():
    os.makedirs(OUT, exist_ok=True)
    # The playing cards and the white pixel of the Pisti sample, drawn once; names differ because a sprite may be in one atlas only.
    for file in sorted(os.listdir(PISTI)):
        if file.endswith(".png") and (file.startswith("card-")):
            shutil.copyfile(os.path.join(PISTI, file), os.path.join(OUT, "lucky-" + file))
    shutil.copyfile(os.path.join(PISTI, "pisti-pixel.png"), os.path.join(OUT, "lucky-pixel.png"))
    base.setup()
    done = []
    for name in names():
        draw(name)
        done.append(name)
    return done


if __name__ == "__main__":
    main()
