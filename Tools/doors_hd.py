"""
HD door frames for STARFORGE, made in Blender from the station's own BM door sprites.

  python Tools/doors_hd.py extract  WORKDIR          — cut every door frame (closed, open, the opening frames) out of the atlas
  blender -b -P Tools/doors_hd.py -- render WORKDIR   — each frame becomes a relief model (a column per pixel, height by
                                                        brightness, dark seams sunk in), lit from the upper left and
                                                        rendered from above at 4× size
  python Tools/doors_hd.py pack     WORKDIR          — the renders into Resources/Stations/<station>/doors_hd.png + .json

The game plays BM's own door animation with these frames (StationAtlas.GetHD).
"""
import json, os, sys

SCALE = 4
STATION = os.path.join(os.path.dirname(os.path.abspath(__file__)), "..", "Assets", "STARFORGE", "Resources", "Stations", "BoxStation")


def frame_ids(d):
    """Door frames, and the sprites of machines, consoles, closets (shut and open), tables, seats (and what goes over
    the sitter), beds and other objects up to 64 × 64."""
    ids = set()
    for x in d["doors"]:
        ids.add(x["closed"]); ids.add(x["open"]); ids.update(x["anim"])
    sp = d["sprites"]
    for o in d["objects"]:
        if o["kind"] in ("machine", "computer", "closet", "table", "seat", "bed", "object") and o["s"] >= 0:
            r = sp[o["s"]]
            if r["w"] <= 64 and r["h"] <= 64:
                ids.add(o["s"])
            if o.get("over", -1) >= 0:
                ids.add(o["over"])
    for m in d["machines"]:
        if m.get("spriteOpen", -1) >= 0:
            ids.add(m["spriteOpen"])
    ids.discard(-1)
    return sorted(ids)


def extract(work):
    from PIL import Image
    d = json.load(open(os.path.join(STATION, "station.json"), encoding="utf-8-sig"))
    sheets = {}
    os.makedirs(os.path.join(work, "frames"), exist_ok=True)
    n = 0
    for i in frame_ids(d):
        r = d["sprites"][i]
        if r["sheet"] not in sheets:
            sheets[r["sheet"]] = Image.open(os.path.join(STATION, "atlas_%d.png" % r["sheet"])).convert("RGBA")
        im = sheets[r["sheet"]]
        top = im.height - r["y"] - r["h"]   # the atlas rects count from the bottom (Unity)
        im.crop((r["x"], top, r["x"] + r["w"], top + r["h"])).save(os.path.join(work, "frames", "%d.png" % i))
        n += 1
    print("extracted", n)


def render(work):
    import bpy, bmesh, math
    frames = sorted(int(f[:-4]) for f in os.listdir(os.path.join(work, "frames")) if f.endswith(".png"))
    out = os.path.join(work, "renders")
    os.makedirs(out, exist_ok=True)
    bpy.ops.object.select_all(action="SELECT")
    bpy.ops.object.delete()
    sc = bpy.context.scene
    engines = [e.identifier for e in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items]
    sc.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in engines else "BLENDER_EEVEE"
    sc.render.film_transparent = True
    sc.render.image_settings.file_format = "PNG"
    sc.render.image_settings.color_mode = "RGBA"
    sc.view_settings.view_transform = "Standard"
    sc.world = bpy.data.worlds.new("w")
    sc.world.use_nodes = True
    bg = sc.world.node_tree.nodes.get("Background")
    bg.inputs["Color"].default_value = (0.55, 0.58, 0.65, 1)
    bg.inputs["Strength"].default_value = 0.42
    sun = bpy.data.objects.new("sun", bpy.data.lights.new("sun", "SUN"))
    sun.data.energy = 3.4
    sun.data.angle = math.radians(5)
    sun.rotation_euler = (math.radians(52), math.radians(0), math.radians(-135))   # low, from the upper left: long soft shadows off every ridge
    sc.collection.objects.link(sun)
    cam = bpy.data.objects.new("cam", bpy.data.cameras.new("cam"))
    cam.data.type = "ORTHO"
    sc.collection.objects.link(cam)
    sc.camera = cam
    mat = bpy.data.materials.new("px")
    mat.use_nodes = True
    nt = mat.node_tree
    bsdf = nt.nodes.get("Principled BSDF")
    attr = nt.nodes.new("ShaderNodeVertexColor")
    attr.layer_name = "Col"
    nt.links.new(attr.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.42
    bsdf.inputs["Metallic"].default_value = 0.25

    for fid in frames:
        if os.path.exists(os.path.join(out, "%d.png" % fid)):
            continue   # rendered before
        img = bpy.data.images.load(os.path.join(work, "frames", "%d.png" % fid))
        w, h = img.size
        px = list(img.pixels)   # bottom-up rows, RGBA, linear? (PNG is sRGB: Blender gives display values here)
        me = bpy.data.meshes.new("f%d" % fid)
        bm = bmesh.new()
        col = bm.loops.layers.color.new("Col")
        heights = {}
        for y in range(h):
            for x in range(w):
                k = (y * w + x) * 4
                a = px[k + 3]
                if a < 0.4:
                    continue
                r, g, b = px[k], px[k + 1], px[k + 2]
                lum = 0.3 * r + 0.59 * g + 0.11 * b
                heights[(x, y)] = (0.8 + 3.6 * lum) if lum > 0.12 else 0.2   # dark seams and outlines sit deeper
        for (x, y), z in heights.items():
            k = (y * w + x) * 4
            c = (px[k], px[k + 1], px[k + 2], 1.0)
            v = [bm.verts.new(p) for p in ((x, y, 0), (x + 1, y, 0), (x + 1, y + 1, 0), (x, y + 1, 0),
                                            (x, y, z), (x + 1, y, z), (x + 1, y + 1, z), (x, y + 1, z))]
            faces = [(4, 5, 6, 7)]
            # side walls only where the neighbour is lower (or empty)
            if heights.get((x, y - 1), 0) < z: faces.append((0, 1, 5, 4))
            if heights.get((x + 1, y), 0) < z: faces.append((1, 2, 6, 5))
            if heights.get((x, y + 1), 0) < z: faces.append((2, 3, 7, 6))
            if heights.get((x - 1, y), 0) < z: faces.append((3, 0, 4, 7))
            for i, fi in enumerate(faces):
                f = bm.faces.new([v[j] for j in fi])
                shade = 1.0 if i == 0 else 0.82
                for loop in f.loops:
                    loop[col] = (c[0] * shade, c[1] * shade, c[2] * shade, 1.0)
        bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=0.0001)
        bm.to_mesh(me)
        bm.free()
        ob = bpy.data.objects.new("f", me)
        ob.data.materials.append(mat)
        sc.collection.objects.link(ob)
        cam.location = (w / 2, h / 2, 50)
        cam.rotation_euler = (0, 0, 0)
        cam.data.ortho_scale = max(w, h)
        sc.render.resolution_x, sc.render.resolution_y = w * SCALE, h * SCALE
        sc.render.filepath = os.path.join(out, "%d.png" % fid)
        bpy.ops.render.render(write_still=True)
        bpy.data.objects.remove(ob)
        bpy.data.meshes.remove(me)
        bpy.data.images.remove(img)
    print("rendered", len(frames))


def pack(work):
    """2048 × 2048 sheets (doors_hd_0.png, _1, …): Unity here does not keep textures above 2048."""
    from PIL import Image
    renders = os.path.join(work, "renders")
    items = []
    for f in os.listdir(renders):
        if f.endswith(".png"):
            items.append((int(f[:-4]), Image.open(os.path.join(renders, f)).convert("RGBA")))
    items.sort(key=lambda t: (-t[1].height, t[0]))
    S = 2048
    for old in os.listdir(STATION):
        if old.startswith(("doors_hd", "hd_")) or old == "hd.json":
            os.remove(os.path.join(STATION, old))
    sheets, out = [], []
    x = y = row = 0
    cur = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    for fid, im in items:
        if x + im.width > S:
            x, y, row = 0, y + row, 0
        if y + im.height > S:
            sheets.append(cur)
            cur = Image.new("RGBA", (S, S), (0, 0, 0, 0))
            x = y = row = 0
        cur.paste(im, (x, y))
        out.append({"id": fid, "sheet": len(sheets), "x": x, "y": S - y - im.height, "w": im.width, "h": im.height})
        x += im.width
        row = max(row, im.height)
    sheets.append(cur)
    for i, sh in enumerate(sheets):
        sh.save(os.path.join(STATION, "hd_%d.png" % i))
    with open(os.path.join(STATION, "hd.json"), "w", encoding="utf-8") as f:
        json.dump({"scale": SCALE, "sheets": len(sheets), "frames": out}, f)
    print("packed", len(out), "into", len(sheets), "sheets")


if __name__ == "__main__":
    args = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else sys.argv[1:]
    {"extract": extract, "render": render, "pack": pack}[args[0]](args[1])
