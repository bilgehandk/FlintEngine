"""Draws the cards of the Pisti sample game in Blender (run it with `blender --background --python`, or through a
Blender MCP "background" tool): 52 faces, a back and an empty slot, flat shapes lit by emission only so that the
colours come out exactly as written. Writes PNG files into Assets/Game/Source/pisti.atlas.

    blender --background --python tools/pisti_cards.py              # everything
    FLINT_CARDS=card-As,card-back blender --background --python tools/pisti_cards.py   # only these
"""
import math
import os

import bmesh
import bpy

ROOT = os.environ.get("FLINT_ROOT") or os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Assets/Game/Source/pisti.atlas")
PIXELS = (88, 124)          # a card is 1.6 x 2.24 units, 55 pixels per unit
WIDTH, HEIGHT = 1.6, 2.24

INK = (30, 30, 44)
RED = (200, 35, 48)
CREAM = (248, 244, 232)
SUITS = {"s": ("spade", INK), "h": ("heart", RED), "d": ("diamond", RED), "c": ("club", INK)}
RANKS = ["A", "2", "3", "4", "5", "6", "7", "8", "9", "10", "J", "Q", "K"]


def linear(value):
    """sRGB 0..255 to the linear colour Blender wants."""
    v = value / 255.0
    return v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4


def material(color, alpha=1.0):
    material = bpy.data.materials.new("flat")
    material.use_nodes = True
    tree = material.node_tree
    tree.nodes.clear()
    emission = tree.nodes.new("ShaderNodeEmission")
    emission.inputs["Color"].default_value = (linear(color[0]), linear(color[1]), linear(color[2]), 1)
    output = tree.nodes.new("ShaderNodeOutputMaterial")
    if alpha >= 1:
        tree.links.new(emission.outputs[0], output.inputs[0])
    else:
        clear = tree.nodes.new("ShaderNodeBsdfTransparent")
        mix = tree.nodes.new("ShaderNodeMixShader")
        mix.inputs[0].default_value = alpha
        tree.links.new(clear.outputs[0], mix.inputs[1])
        tree.links.new(emission.outputs[0], mix.inputs[2])
        tree.links.new(mix.outputs[0], output.inputs[0])
    return material


def add_object(name, mesh, color, z=0.0, alpha=1.0, location=(0, 0), scale=1.0, rotation=0.0):
    obj = bpy.data.objects.new(name, mesh)
    obj.data.materials.append(material(color, alpha))
    obj.location = (location[0], location[1], z)
    obj.scale = (scale, scale, 1)
    obj.rotation_euler = (0, 0, rotation)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def polygon(points):
    mesh = bpy.data.meshes.new("poly")
    bm = bmesh.new()
    verts = [bm.verts.new((x, y, 0)) for x, y in points]
    bm.faces.new(verts)
    bm.to_mesh(mesh)
    bm.free()
    return mesh


def disc(radius, center=(0, 0), segments=32):
    return [(center[0] + radius * math.cos(2 * math.pi * i / segments),
             center[1] + radius * math.sin(2 * math.pi * i / segments)) for i in range(segments)]


def rounded_rect(width, height, radius, steps=8):
    points = []
    for corner, (cx, cy) in enumerate(((1, 1), (-1, 1), (-1, -1), (1, -1))):
        center = (cx * (width / 2 - radius), cy * (height / 2 - radius))
        start = corner * math.pi / 2
        for i in range(steps + 1):
            angle = start + (math.pi / 2) * i / steps
            points.append((center[0] + radius * math.cos(angle), center[1] + radius * math.sin(angle)))
    return polygon(points)


def pieces(parts):
    """One mesh from several overlapping polygons: they all have the same colour, so the overlap does not show."""
    mesh = bpy.data.meshes.new("pieces")
    bm = bmesh.new()
    for points in parts:
        verts = [bm.verts.new((x, y, 0)) for x, y in points]
        bm.faces.new(verts)
    bm.to_mesh(mesh)
    bm.free()
    return mesh


def suit_mesh(kind):
    """A suit symbol about one unit high, centered."""
    if kind == "diamond":
        return pieces([[(0, 0.5), (0.36, 0), (0, -0.5), (-0.36, 0)]])
    if kind == "heart":
        return pieces([disc(0.27, (-0.22, 0.14)), disc(0.27, (0.22, 0.14)), [(-0.47, 0.06), (0.47, 0.06), (0, -0.5)]])
    if kind == "spade":
        return pieces([disc(0.27, (-0.22, -0.14)), disc(0.27, (0.22, -0.14)), [(-0.47, -0.06), (0.47, -0.06), (0, 0.5)],
                       [(0, -0.1), (0.16, -0.5), (-0.16, -0.5)]])
    return pieces([disc(0.22, (0, 0.27)), disc(0.22, (-0.25, -0.07)), disc(0.22, (0.25, -0.07)), disc(0.2, (0, 0.05)),
                   [(0, -0.05), (0.13, -0.5), (-0.13, -0.5)]])


def label(text, size, color, location, rotation=0.0, z=0.05):
    curve = bpy.data.curves.new("text", "FONT")
    curve.body = text
    curve.size = size
    curve.align_x = "CENTER"
    curve.align_y = "CENTER"
    curve.extrude = 0.0
    obj = bpy.data.objects.new("label", curve)
    obj.data.materials.append(material(color))
    obj.location = (location[0], location[1], z)
    obj.rotation_euler = (0, 0, rotation)
    bpy.context.scene.collection.objects.link(obj)
    return obj


def clear_cards():
    # Everything but the camera, also what a default scene brings (a cube, a light).
    for obj in list(bpy.data.objects):
        if obj.type != "CAMERA":
            bpy.data.objects.remove(obj, do_unlink=True)
    for datablock in (bpy.data.meshes, bpy.data.curves, bpy.data.materials):
        for item in list(datablock):
            if item.users == 0:
                datablock.remove(item)


def face(rank, suit_key):
    kind, color = SUITS[suit_key]
    add_object("edge", rounded_rect(WIDTH, HEIGHT, 0.17), INK, 0.0)
    add_object("paper", rounded_rect(WIDTH - 0.09, HEIGHT - 0.09, 0.13), CREAM, 0.01)
    # the corners, the second one upside down
    for sign, turn in ((1, 0.0), (-1, math.pi)):
        label(rank, 0.5 if len(rank) == 1 else 0.42, color, (sign * -0.52, sign * 0.80), turn)
        add_object("pip", suit_mesh(kind), color, 0.03, location=(sign * -0.52, sign * 0.36), scale=0.3, rotation=turn)
    if rank in ("J", "Q", "K"):
        # a framed letter with the suit above and below it, clear of the corners
        add_object("frame", rounded_rect(0.8, 1.32, 0.1), color, 0.02)
        add_object("inner", rounded_rect(0.7, 1.22, 0.08), CREAM, 0.03)
        label(rank, 0.95, color, (0, 0.0), 0.0)
        add_object("pip", suit_mesh(kind), color, 0.04, location=(0, 0.45), scale=0.22)
        add_object("pip", suit_mesh(kind), color, 0.04, location=(0, -0.45), scale=0.22, rotation=math.pi)
    else:
        add_object("big", suit_mesh(kind), color, 0.03, location=(0, 0), scale=0.8 if rank == "A" else 0.7)


def back():
    add_object("edge", rounded_rect(WIDTH, HEIGHT, 0.17), INK, 0.0)
    add_object("paper", rounded_rect(WIDTH - 0.09, HEIGHT - 0.09, 0.13), CREAM, 0.01)
    add_object("blue", rounded_rect(WIDTH - 0.2, HEIGHT - 0.2, 0.09), (36, 62, 140), 0.02)
    light = (92, 132, 214)
    for row in range(-3, 4):
        for column in range(-2, 3):
            if (row + column) % 2 == 0:
                add_object("lozenge", polygon([(0, 0.17), (0.12, 0), (0, -0.17), (-0.12, 0)]), light, 0.03,
                           location=(column * 0.27, row * 0.27))
    add_object("ring", polygon(disc(0.46)), CREAM, 0.04)
    add_object("core", polygon(disc(0.4)), (36, 62, 140), 0.05)
    add_object("star", polygon([(0, 0.34), (0.1, 0.1), (0.34, 0), (0.1, -0.1), (0, -0.34), (-0.1, -0.1), (-0.34, 0), (-0.1, 0.1)]),
               CREAM, 0.06)


def slot():
    add_object("edge", rounded_rect(WIDTH, HEIGHT, 0.17), (255, 255, 255), 0.0, alpha=0.55)
    add_object("hole", rounded_rect(WIDTH - 0.1, HEIGHT - 0.1, 0.13), (10, 40, 22), 0.01, alpha=0.5)


def setup():
    scene = bpy.context.scene
    scene.world = None
    scene.render.engine = "CYCLES"
    scene.cycles.device = "CPU"
    scene.cycles.samples = 24
    scene.cycles.use_denoising = False
    scene.cycles.filter_width = 1.2
    scene.render.resolution_x, scene.render.resolution_y = PIXELS
    scene.render.resolution_percentage = 100
    scene.render.film_transparent = True
    scene.render.image_settings.file_format = "PNG"
    scene.render.image_settings.color_mode = "RGBA"
    scene.view_settings.view_transform = "Standard"
    scene.view_settings.look = "None"
    camera = next((obj for obj in bpy.data.objects if obj.type == "CAMERA"), None)
    if camera is None:
        camera = bpy.data.objects.new("camera", bpy.data.cameras.new("camera"))
    if camera.name not in scene.collection.objects:
        scene.collection.objects.link(camera)
    camera.data.type = "ORTHO"
    camera.data.ortho_scale = HEIGHT
    camera.location = (0, 0, 5)
    camera.rotation_euler = (0, 0, 0)
    scene.camera = camera


def names():
    every = ["card-back", "card-slot"] + [f"card-{rank}{suit}" for suit in SUITS for rank in RANKS]
    wanted = os.environ.get("FLINT_CARDS")
    return [n for n in every if n in wanted.split(",")] if wanted else every


def draw(name):
    clear_cards()
    if name == "card-back":
        back()
    elif name == "card-slot":
        slot()
    else:
        face(name[len("card-"):-1], name[-1])
    scene = bpy.context.scene
    scene.render.filepath = os.path.join(OUT, name + ".png")
    bpy.ops.render.render(write_still=True)


def main():
    os.makedirs(OUT, exist_ok=True)
    setup()
    done = []
    for name in names():
        draw(name)
        done.append(name)
    return done


if __name__ == "__main__":
    main()
