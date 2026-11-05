"""
STARFORGE 3D machine kits, built in Blender from code (run: blender -b -P Tools/blender_kits.py -- OUTDIR [PREVIEW.png]).

Every kit is one tile of floor: x east 0..1, y north 0..1, z up (1 = one tile). The game draws a kit with SS13's
oblique view (screen y = y + K*z) and paints the machine's own BM sprite onto it along that view, so each of the
hundreds of consoles, vendors and lockers keeps its BM look on a lit 3D body. The materials only name the surface
kind (body, trim, dark, metal, glass, screen, light): the game shades them (glow, gloss).

Output: OBJ text files (<kit>.txt for Unity's TextAsset loader) with 'usemtl' groups; nothing from BM is copied here.
"""
import bpy, bmesh, math, os, sys
from mathutils import Vector, Matrix

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
OUT = argv[0] if argv else os.path.join(os.path.dirname(__file__), "..", "Assets", "STARFORGE", "Resources", "Models", "kits")
PREVIEW = argv[1] if len(argv) > 1 else None
os.makedirs(OUT, exist_ok=True)

MATS = ["body", "trim", "dark", "metal", "glass", "screen", "light"]
COLORS = {"body": (0.55, 0.6, 0.66, 1), "trim": (0.35, 0.38, 0.42, 1), "dark": (0.12, 0.13, 0.15, 1), "metal": (0.75, 0.77, 0.8, 1),
          "glass": (0.4, 0.75, 0.9, 1), "screen": (0.2, 0.9, 0.6, 1), "light": (1.0, 0.8, 0.3, 1)}


def clear():
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete()
    for m in list(bpy.data.meshes):
        bpy.data.meshes.remove(m)


def material(name):
    m = bpy.data.materials.get(name)
    if m is None:
        m = bpy.data.materials.new(name)
        m.diffuse_color = COLORS[name]
        m.use_nodes = True
        bsdf = m.node_tree.nodes.get("Principled BSDF")
        if bsdf:
            bsdf.inputs["Base Color"].default_value = COLORS[name]
            if name in ("screen", "light"):
                bsdf.inputs["Emission Color"].default_value = COLORS[name]
                bsdf.inputs["Emission Strength"].default_value = 2.0
            bsdf.inputs["Roughness"].default_value = 0.15 if name in ("glass", "metal") else 0.55
    return m


def finish(obj, mat, bevel):
    obj.data.materials.append(material(mat))
    if bevel > 0:
        mod = obj.modifiers.new("bevel", "BEVEL")
        mod.width = bevel
        mod.segments = 3
        mod.limit_method = "ANGLE"
    return obj


def box(x0, y0, z0, x1, y1, z1, mat="body", bevel=0.02, name="box"):
    bpy.ops.mesh.primitive_cube_add(size=1, location=((x0 + x1) / 2, (y0 + y1) / 2, (z0 + z1) / 2))
    o = bpy.context.active_object
    o.name = name
    o.scale = (x1 - x0, y1 - y0, z1 - z0)
    bpy.ops.object.transform_apply(scale=True)
    return finish(o, mat, bevel)


def cyl(cx, cy, z0, z1, r, mat="body", verts=24, bevel=0.015, axis="z", name="cyl"):
    bpy.ops.mesh.primitive_cylinder_add(vertices=verts, radius=r, depth=z1 - z0, location=(cx, cy, (z0 + z1) / 2))
    o = bpy.context.active_object
    o.name = name
    if axis == "x":
        o.rotation_euler = (0, math.radians(90), 0)
        bpy.ops.object.transform_apply(rotation=True)
    return finish(o, mat, bevel)


def sphere(cx, cy, cz, r, mat="body", name="dome"):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=24, ring_count=12, radius=r, location=(cx, cy, cz))
    o = bpy.context.active_object
    o.name = name
    return finish(o, mat, 0)


def wedge(x0, x1, y0, y1, zf, zb, z0, mat="dark", name="deck"):
    """A sloped slab: front edge at height zf (y0), back edge at zb (y1), down to z0."""
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    v = [bm.verts.new(p) for p in [(x0, y0, z0), (x1, y0, z0), (x1, y1, z0), (x0, y1, z0), (x0, y0, zf), (x1, y0, zf), (x1, y1, zb), (x0, y1, zb)]]
    for f in [(0, 1, 2, 3), (4, 7, 6, 5), (0, 4, 5, 1), (1, 5, 6, 2), (2, 6, 7, 3), (3, 7, 4, 0)]:
        bm.faces.new([v[i] for i in f])
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.to_mesh(me)
    bm.free()
    o = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(o)
    return finish(o, mat, 0.01)


def tilt(o, deg, pivot):
    """Leans an object back (around the x axis through pivot)."""
    M = Matrix.Translation(pivot) @ Matrix.Rotation(math.radians(deg), 4, "X") @ Matrix.Translation(-Vector(pivot))
    o.data.transform(M)
    o.data.update()


# ------------------------------------------------------------------ kits

def kit_console():
    box(0.06, 0.14, 0.0, 0.94, 0.80, 0.05, "dark", 0.01, "plinth")
    box(0.07, 0.15, 0.05, 0.93, 0.79, 0.42, "body", 0.03, "cabinet")
    for i in range(4):   # vent slits on the front
        box(0.16 + i * 0.05, 0.135, 0.12, 0.19 + i * 0.05, 0.16, 0.30, "dark", 0.0, "vent")
    wedge(0.10, 0.90, 0.14, 0.52, 0.44, 0.52, 0.40, "trim", "deck")
    for row in range(3):  # keys
        for k in range(8):
            box(0.15 + k * 0.088, 0.19 + row * 0.1, 0.45 + row * 0.022, 0.21 + k * 0.088, 0.25 + row * 0.1, 0.47 + row * 0.022, "metal", 0.004, "key")
    mon = box(0.09, 0.54, 0.42, 0.91, 0.76, 0.98, "body", 0.03, "monitor")
    scr = box(0.15, 0.525, 0.50, 0.85, 0.56, 0.92, "screen", 0.0, "screen")
    for o in (mon, scr):
        tilt(o, -12, (0.5, 0.65, 0.42))
    box(0.40, 0.62, 0.40, 0.60, 0.72, 0.46, "trim", 0.01, "neck")
    for side in (0.055, 0.925):          # side grilles
        for i in range(5):
            box(side, 0.30 + i * 0.08, 0.12, side + 0.02, 0.34 + i * 0.08, 0.34, "dark", 0.0, "grille")
    box(0.20, 0.78, 0.02, 0.80, 0.84, 0.10, "dark", 0.01, "conduit")     # cables out of the back
    box(0.80, 0.16, 0.36, 0.86, 0.18, 0.40, "light", 0.003, "led")      # power led
    box(0.70, 0.16, 0.36, 0.76, 0.18, 0.40, "screen", 0.003, "led2")


def kit_vending():
    box(0.05, 0.16, 0.0, 0.95, 0.84, 0.06, "dark", 0.01, "plinth")
    box(0.06, 0.17, 0.06, 0.94, 0.83, 1.26, "body", 0.035, "cabinet")
    box(0.11, 0.15, 0.30, 0.66, 0.19, 1.10, "glass", 0.01, "window")
    for s in range(4):    # shelves behind the glass
        box(0.12, 0.17, 0.38 + s * 0.18, 0.65, 0.22, 0.40 + s * 0.18, "metal", 0.0, "shelf")
    box(0.70, 0.15, 0.62, 0.89, 0.19, 1.05, "trim", 0.01, "panel")
    for b in range(4):
        box(0.73, 0.14, 0.68 + b * 0.08, 0.86, 0.16, 0.72 + b * 0.08, "light", 0.004, "button")
    box(0.72, 0.14, 0.45, 0.87, 0.17, 0.55, "dark", 0.005, "slot")
    box(0.11, 0.14, 0.10, 0.66, 0.19, 0.24, "dark", 0.01, "tray")
    box(0.06, 0.15, 1.14, 0.94, 0.85, 1.32, "screen", 0.02, "sign")
    box(0.08, 0.13, 1.10, 0.92, 0.16, 1.13, "light", 0.004, "strip")    # a lamp strip under the sign
    for x in (0.09, 0.91):
        box(x - 0.015, 0.15, 0.08, x + 0.015, 0.17, 1.10, "metal", 0.005, "rail")


def kit_locker():
    box(0.12, 0.30, 0.0, 0.88, 0.82, 0.04, "dark", 0.01, "plinth")
    box(0.12, 0.31, 0.04, 0.88, 0.81, 1.22, "body", 0.03, "body")
    box(0.16, 0.36, 0.08, 0.84, 0.40, 1.16, "dark", 0.0, "inside")   # seen when the door is open
    box(0.20, 0.40, 0.55, 0.80, 0.78, 0.58, "metal", 0.005, "shelf")
    for i in range(4):                 # vents on the top
        box(0.24 + i * 0.14, 0.45, 1.22, 0.32 + i * 0.14, 0.72, 1.24, "dark", 0.0, "topvent")


def kit_locker_door():
    box(0.13, 0.27, 0.05, 0.87, 0.31, 1.20, "body", 0.015, "door")
    for i in range(5):
        box(0.30, 0.255, 0.92 + i * 0.045, 0.70, 0.275, 0.94 + i * 0.045, "dark", 0.0, "vent")
    box(0.76, 0.24, 0.52, 0.81, 0.28, 0.70, "metal", 0.008, "handle")
    box(0.30, 0.255, 0.18, 0.70, 0.275, 0.30, "trim", 0.005, "plate")
    box(0.74, 0.245, 0.74, 0.80, 0.27, 0.80, "light", 0.003, "lockled")   # the lock light
    for z in (0.12, 1.12):
        for x in (0.17, 0.83):
            box(x - 0.012, 0.25, z - 0.012, x + 0.012, 0.27, z + 0.012, "metal", 0.0, "bolt")


def kit_crate():
    box(0.06, 0.20, 0.0, 0.94, 0.80, 0.52, "body", 0.03, "crate")
    for x in (0.08, 0.48, 0.88):
        box(x - 0.02, 0.18, 0.02, x + 0.04, 0.82, 0.50, "trim", 0.01, "rib")
    box(0.06, 0.18, 0.20, 0.94, 0.82, 0.26, "trim", 0.01, "band")


def kit_crate_lid():
    box(0.05, 0.19, 0.52, 0.95, 0.81, 0.60, "trim", 0.02, "lid")
    box(0.44, 0.17, 0.48, 0.56, 0.21, 0.56, "metal", 0.005, "latch")


def kit_canister():
    for a in range(4):
        ang = a * math.pi / 2 + math.pi / 4
        box(0.5 + math.cos(ang) * 0.24 - 0.03, 0.5 + math.sin(ang) * 0.24 - 0.03, 0.0, 0.5 + math.cos(ang) * 0.24 + 0.03, 0.5 + math.sin(ang) * 0.24 + 0.03, 0.06, "dark", 0.005, "foot")
    cyl(0.5, 0.5, 0.05, 0.78, 0.30, "body", 32, 0.02)
    cyl(0.5, 0.5, 0.36, 0.46, 0.305, "trim", 32, 0.01, name="band")
    sphere(0.5, 0.5, 0.78, 0.30, "body")
    cyl(0.5, 0.5, 1.02, 1.08, 0.07, "metal", 16)
    cyl(0.5, 0.5, 1.08, 1.11, 0.11, "light", 16, name="valve")


def kit_tank():
    for x in (0.18, 0.82):
        box(x - 0.05, 0.22, 0.0, x + 0.05, 0.78, 0.22, "dark", 0.01, "leg")
    cyl(0.5, 0.5, 0.08, 0.92, 0.32, "body", 32, 0.02, axis="x")
    for x in (0.08, 0.92):
        o = sphere(x, 0.5, 0.5, 0.32, "body")
        o.scale = (0.25, 1, 1)
    cyl(0.5, 0.5, 0.30, 0.38, 0.325, "trim", 32, 0.01, axis="x", name="band")
    box(0.45, 0.45, 0.80, 0.55, 0.55, 0.92, "metal", 0.01, "cap")
    box(0.40, 0.14, 0.38, 0.60, 0.20, 0.50, "light", 0.01, "valve")


def kit_machine():
    box(0.04, 0.12, 0.0, 0.96, 0.88, 0.05, "dark", 0.01, "plinth")
    box(0.05, 0.13, 0.05, 0.95, 0.87, 0.70, "body", 0.035, "body")
    box(0.12, 0.11, 0.18, 0.88, 0.15, 0.58, "trim", 0.01, "panel")
    box(0.18, 0.10, 0.30, 0.62, 0.13, 0.52, "screen", 0.005, "display")
    box(0.68, 0.10, 0.30, 0.82, 0.13, 0.36, "light", 0.004, "lamp")
    box(0.68, 0.10, 0.42, 0.82, 0.13, 0.48, "light", 0.004, "lamp")
    box(0.20, 0.30, 0.70, 0.80, 0.80, 0.84, "metal", 0.03, "hopper")
    box(0.26, 0.36, 0.80, 0.74, 0.74, 0.86, "dark", 0.0, "mouth")
    for i in range(6):                 # hazard stripes on the front foot
        box(0.10 + i * 0.14, 0.115, 0.06, 0.16 + i * 0.14, 0.13, 0.13, "light" if i % 2 == 0 else "dark", 0.0, "stripe")
    for side in (0.035, 0.945):
        for i in range(4):
            box(side, 0.30 + i * 0.12, 0.25, side + 0.02, 0.36 + i * 0.12, 0.55, "dark", 0.0, "vent")


def kit_tall():
    box(0.06, 0.18, 0.0, 0.94, 0.86, 0.05, "dark", 0.01, "plinth")
    box(0.07, 0.19, 0.05, 0.93, 0.85, 1.28, "body", 0.035, "body")
    for i in range(3):
        box(0.12, 0.17, 0.18 + i * 0.36, 0.88, 0.21, 0.46 + i * 0.36, "trim", 0.01, "panel")
        box(0.16, 0.16, 0.38 + i * 0.36, 0.84, 0.18, 0.42 + i * 0.36, "light", 0.003, "strip")
    box(0.07, 0.18, 1.20, 0.93, 0.86, 1.30, "metal", 0.02, "cap")
    for i in range(6):                 # a column of status lights
        box(0.82, 0.165, 0.16 + i * 0.16, 0.88, 0.19, 0.22 + i * 0.16, "light" if i % 2 == 0 else "screen", 0.003, "status")


def kit_low():
    box(0.04, 0.10, 0.0, 0.96, 0.90, 0.06, "dark", 0.01, "plinth")
    box(0.05, 0.11, 0.06, 0.95, 0.89, 0.34, "body", 0.03, "body")
    box(0.12, 0.18, 0.30, 0.88, 0.82, 0.37, "glass", 0.01, "top")
    box(0.10, 0.09, 0.14, 0.40, 0.12, 0.24, "light", 0.004, "lamp")


def kit_bin():
    cyl(0.5, 0.5, 0.0, 0.06, 0.34, "dark", 32)
    cyl(0.5, 0.5, 0.06, 0.62, 0.32, "body", 32, 0.02)
    cyl(0.5, 0.5, 0.58, 0.66, 0.34, "trim", 32, 0.01, name="rim")
    cyl(0.5, 0.5, 0.63, 0.665, 0.26, "dark", 32, 0.0, name="hole")
    box(0.40, 0.16, 0.20, 0.60, 0.19, 0.30, "light", 0.005, "lamp")


# ------------------------------------------------------------------ doors: a frame and moving parts
# The game slides or rolls the moving parts by the door's opening (DoorState.Anim) and keeps the door's sprite stuck
# to them, so the leaves carry their own paint as they go.

def kit_airlock_frame():
    # thin in depth (y 0.44..0.56): seen from the game's angle the top of the frame is only a sliver, not a ledge
    for x0, x1 in ((0.0, 0.13), (0.87, 1.0)):
        box(x0, 0.44, 0.0, x1, 0.56, 0.96, "trim", 0.008, "post")
        box(x0 + 0.03, 0.435, 0.30, x1 - 0.03, 0.445, 0.62, "light", 0.0, "postlight")
    box(0.0, 0.44, 0.86, 1.0, 0.56, 0.96, "trim", 0.008, "lintel")
    box(0.10, 0.435, 0.88, 0.90, 0.445, 0.94, "dark", 0.0, "hazard")
    box(0.0, 0.46, 0.0, 1.0, 0.54, 0.01, "dark", 0.0, "track")


def leaf(x0, x1, name):
    box(x0, 0.47, 0.0, x1, 0.53, 0.86, "body", 0.006, name)
    box(x0 + 0.05, 0.465, 0.50, x1 - 0.05, 0.475, 0.76, "glass", 0.0, name + "win")
    box(x0 + 0.02, 0.465, 0.10, x1 - 0.02, 0.475, 0.16, "trim", 0.0, name + "kick")


def kit_airlock_left():
    leaf(0.13, 0.50, "leafL")


def kit_airlock_right():
    leaf(0.50, 0.87, "leafR")


def kit_shutter_frame():
    for x0, x1 in ((0.0, 0.08), (0.92, 1.0)):
        box(x0, 0.36, 0.0, x1, 0.64, 0.96, "dark", 0.012, "rail")
    box(0.0, 0.34, 0.86, 1.0, 0.66, 1.02, "trim", 0.02, "housing")


def kit_shutter_panel():
    for i in range(9):
        z = 0.02 + i * 0.095
        box(0.08, 0.45, z, 0.92, 0.55, z + 0.085, "metal" if i % 2 else "body", 0.008, "slat")
    box(0.08, 0.44, 0.0, 0.92, 0.56, 0.04, "light", 0.004, "foot")


def kit_firelock_frame():
    for x0, x1 in ((0.0, 0.07), (0.93, 1.0)):
        box(x0, 0.40, 0.0, x1, 0.60, 0.92, "trim", 0.01, "rail")
    box(0.0, 0.38, 0.84, 1.0, 0.62, 0.96, "trim", 0.015, "housing")
    box(0.04, 0.37, 0.87, 0.96, 0.39, 0.90, "light", 0.0, "stripe")


def kit_firelock_panel():
    # six sections, so it goes up into the housing one by one like the shutter slats
    for i in range(6):
        z = i * 0.14
        box(0.07, 0.47, z + 0.004, 0.93, 0.53, z + 0.136, "body", 0.006, "section")
        box(0.12, 0.465, z + 0.05, 0.88, 0.475, z + 0.09, "light" if i % 2 == 0 else "dark", 0.0, "stripe")


def kit_windoor_frame():
    for x0, x1 in ((0.0, 0.06), (0.94, 1.0)):
        box(x0, 0.44, 0.0, x1, 0.56, 0.92, "metal", 0.01, "post")
    box(0.0, 0.44, 0.88, 1.0, 0.56, 0.95, "metal", 0.01, "track")


def kit_windoor_panel():
    box(0.06, 0.48, 0.02, 0.94, 0.52, 0.88, "glass", 0.006, "pane")
    box(0.06, 0.47, 0.02, 0.10, 0.53, 0.88, "metal", 0.0, "edge")
    box(0.80, 0.465, 0.40, 0.86, 0.48, 0.52, "light", 0.003, "handle")


KITS = {
    "windoor_frame": kit_windoor_frame, "windoor_panel": kit_windoor_panel,
    "airlock_frame": kit_airlock_frame, "airlock_left": kit_airlock_left, "airlock_right": kit_airlock_right,
    "shutter_frame": kit_shutter_frame, "shutter_panel": kit_shutter_panel,
    "firelock_frame": kit_firelock_frame, "firelock_panel": kit_firelock_panel,
    "console": kit_console, "vending": kit_vending, "locker": kit_locker, "locker_door": kit_locker_door,
    "crate": kit_crate, "crate_lid": kit_crate_lid, "canister": kit_canister, "tank": kit_tank,
    "machine": kit_machine, "tall": kit_tall, "low": kit_low, "bin": kit_bin,
}


def build(name):
    clear()
    KITS[name]()
    objs = [o for o in bpy.context.scene.objects if o.type == "MESH"]
    for o in objs:
        bpy.context.view_layer.objects.active = o
        for m in list(o.modifiers):
            bpy.ops.object.modifier_apply(modifier=m.name)
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs:
        o.select_set(True)
    bpy.context.view_layer.objects.active = objs[0]
    bpy.ops.object.join()
    o = bpy.context.active_object
    o.name = name
    bpy.ops.object.mode_set(mode="EDIT")
    bpy.ops.mesh.select_all(action="SELECT")
    bpy.ops.mesh.quads_convert_to_tris()
    bpy.ops.object.mode_set(mode="OBJECT")
    return o


def export(o, name):
    """Triangles as text: 't SLOT x0 y0 z0 x1 y1 z1 x2 y2 z2 nx ny nz' (flat normal; SLOT indexes MATS)."""
    me = o.data
    me.calc_loop_triangles()
    lines = ["# STARFORGE kit " + name + " (Tools/blender_kits.py): x east, y north, z up, 1 = one tile"]
    for tri in me.loop_triangles:
        mat = o.material_slots[me.polygons[tri.polygon_index].material_index].material
        slot = MATS.index(mat.name.split(".")[0]) if mat is not None and mat.name.split(".")[0] in MATS else 0
        vs = [me.vertices[i].co for i in tri.vertices]
        n = tri.normal
        lines.append("t %d %s %.3f %.3f %.3f" % (slot, " ".join("%.4f %.4f %.4f" % (v.x, v.y, v.z) for v in vs), n.x, n.y, n.z))
    path = os.path.join(OUT, name + ".txt")
    with open(path, "w", encoding="utf-8") as f:
        f.write(chr(10).join(lines) + chr(10))
    print("kit", name, "tris", len(me.loop_triangles), "->", path)


for name in KITS:
    export(build(name), name)

if PREVIEW:
    clear()
    names = [n for n in KITS if not n.endswith(("_door", "_lid")) and not n.startswith(("airlock", "shutter", "firelock"))] + ["airlock_frame", "shutter_frame"]
    for i, name in enumerate(names):
        KITS[name]()
        if name in ("locker", "crate"):
            KITS[name + ("_door" if name == "locker" else "_lid")]()
        if name == "airlock_frame":
            kit_airlock_left(); kit_airlock_right()
        if name == "shutter_frame":
            kit_shutter_panel()
        for o in bpy.context.scene.objects:
            if o.type == "MESH" and "placed" not in o:
                o["placed"] = 1
                o.location.x += (i % 5) * 1.3
                o.location.y += -(i // 5) * 1.6
    sc = bpy.context.scene
    cam_data = bpy.data.cameras.new("cam")
    cam_data.type = "ORTHO"
    cam_data.ortho_scale = 8.0
    cam = bpy.data.objects.new("cam", cam_data)
    sc.collection.objects.link(cam)
    cam.location = (3.1, -9.0, 9.0)
    cam.rotation_euler = (math.radians(48), 0, 0)
    sc.camera = cam
    sun_data = bpy.data.lights.new("sun", "SUN")
    sun_data.energy = 3.0
    sun = bpy.data.objects.new("sun", sun_data)
    sun.rotation_euler = (math.radians(40), math.radians(-25), math.radians(20))
    sc.collection.objects.link(sun)
    bpy.ops.mesh.primitive_plane_add(size=30, location=(3, -2, 0))
    floor = bpy.context.active_object
    floor.data.materials.append(material("trim"))
    sc.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items] else "BLENDER_EEVEE"
    sc.render.resolution_x, sc.render.resolution_y = 1400, 900
    sc.render.filepath = PREVIEW
    sc.world = sc.world or bpy.data.worlds.new("w")
    sc.world.color = (0.05, 0.06, 0.08)
    bpy.ops.render.render(write_still=True)
    print("preview", PREVIEW)
