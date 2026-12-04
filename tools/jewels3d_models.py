"""Models the gems and the board tile of the Jewels 3D sample in Blender and writes them as binary glTF into
Assets/Game/Source. Shapes follow the 2D pictures, so that colour is never the only difference.

    blender --background --factory-startup --python tools/jewels3d_models.py
"""
import math
import os

import bmesh
import bpy

ROOT = os.environ.get("FLINT_ROOT") or os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
OUT = os.path.join(ROOT, "Assets/Game/Source")


def linear(value):
    """sRGB 0..255 to the linear colour Blender wants."""
    v = value / 255.0
    return v / 12.92 if v <= 0.04045 else ((v + 0.055) / 1.055) ** 2.4


def material(name, colour):
    made = bpy.data.materials.new(name)
    made.use_nodes = True
    surface = made.node_tree.nodes["Principled BSDF"]
    surface.inputs["Base Color"].default_value = (*(linear(c) for c in colour), 1)
    return made


def spindle(corners, top, bottom, inner=None, turn=math.pi / 2):
    """Points around the equator, pulled together above and below; every other one nearer the middle for a star."""
    def build(mesh):
        count = len(corners)
        ring = [mesh.verts.new((x, y, 0)) for x, y in corners]
        up, down = mesh.verts.new((0, 0, top)), mesh.verts.new((0, 0, -bottom))
        for i in range(count):
            a, b = ring[i], ring[(i + 1) % count]
            mesh.faces.new((a, b, up))
            mesh.faces.new((b, a, down))
    return build


def around(count, radius, turn=math.pi / 2, inner=None):
    points = []
    for i in range(count):
        r = radius if inner is None or i % 2 == 0 else inner
        angle = turn + math.tau * i / count
        points.append((r * math.cos(angle), r * math.sin(angle)))
    return points


def bevelled_box(half_x, half_y, half_z, width, middle_z=0.0):
    def build(mesh):
        bmesh.ops.create_cube(mesh, size=2)
        for v in mesh.verts:
            v.co.x *= half_x
            v.co.y *= half_y
            v.co.z = v.co.z * half_z + middle_z
        bmesh.ops.bevel(mesh, geom=list(mesh.edges), offset=width, segments=1, affect="EDGES", profile=0.5)
    return build


def ball(radius):
    def build(mesh):
        bmesh.ops.create_icosphere(mesh, subdivisions=2, radius=radius)
    return build


def export(name, colour, build):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    shape = bmesh.new()
    build(shape)
    bmesh.ops.recalc_face_normals(shape, faces=shape.faces)
    mesh = bpy.data.meshes.new(name)
    shape.to_mesh(mesh)
    shape.free()
    for polygon in mesh.polygons:
        polygon.use_smooth = False
    mesh.materials.append(material(name, colour))
    thing = bpy.data.objects.new(name, mesh)
    bpy.context.scene.collection.objects.link(thing)
    path = os.path.join(OUT, name + ".glb")
    bpy.ops.export_scene.gltf(filepath=path, export_format="GLB", export_yup=True)
    print("wrote", path, len(mesh.polygons), "faces")


def main():
    # Blender's z is up; the exporter turns it into glTF's y.
    export("jewel3d-ruby", (226, 54, 74), spindle(around(4, 0.40), 0.34, 0.30))
    export("jewel3d-amber", (247, 160, 38), spindle(around(3, 0.44), 0.34, 0.30))
    export("jewel3d-topaz", (240, 216, 62), spindle(around(10, 0.44, inner=0.22), 0.28, 0.24))
    export("jewel3d-emerald", (46, 184, 106), bevelled_box(0.27, 0.27, 0.25, 0.09))
    export("jewel3d-sapphire", (56, 126, 232), ball(0.34))
    # Its top lies at height zero.
    export("jewel3d-tile", (255, 255, 255), bevelled_box(0.48, 0.48, 0.10, 0.045, -0.10))


main()
