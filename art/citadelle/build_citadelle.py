"""Builds the Citadelle 3D greybox-plus map from citadelle_layout.json (exported from the v3 engine grid).

Run (Blender 4.x or 5.x, headless):
  blender -b --factory-startup --python art/citadelle/build_citadelle.py -- art/citadelle/citadelle_layout.json OUT_DIR [--render]

Outputs in OUT_DIR: citadelle.blend, citadelle.fbx (Unity: -Z forward, Y up, meters) and, with --render, preview PNGs.
The 3D layout matches the simulation exactly: every open cell is floor, every closed cell next to the playable space is wall,
cover boxes are crate stacks, the three chokepoints get gate arches. Original fictional layout (no real map reproduced).
"""
import bpy, bmesh, json, math, os, sys

argv = sys.argv[sys.argv.index("--") + 1:] if "--" in sys.argv else []
LAYOUT = argv[0] if argv else "art/citadelle/citadelle_layout.json"
OUT = argv[1] if len(argv) > 1 else "art/citadelle/out"
RENDER = "--render" in argv
os.makedirs(OUT, exist_ok=True)
L = json.load(open(LAYOUT))
W, H, S = L["W"], L["H"], L["cellMeters"]
OPEN = [c == "1" for c in L["open"]]
WALL_H, CRATE_H = 4.5, 1.1

# ---------- scene
bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
scene.unit_settings.system = "METRIC"
scene.unit_settings.scale_length = 1.0

def is_open(x, y):
    return 0 <= x < W and 0 <= y < H and OPEN[y * W + x]

def area_of(x, y):
    for a in L["areas"]:
        r = a["r"]
        if r[0] <= x + 0.5 < r[0] + r[2] and r[1] <= y + 0.5 < r[1] + r[3]:
            return a["name"]
    return ""

THEME = {  # area -> floor theme
    "Spawn T": "sand", "Extérieur long": "sand", "Long A": "stoneWarm", "Fosse": "stoneWarm", "Site A": "siteA", "Rampe A": "stoneWarm", "Court A": "stoneWarm",
    "Haut mid": "sand", "Mid": "sand", "Mid CT": "stoneCool", "Allée CT": "stoneCool", "Spawn CT": "stoneCool",
    "Connecteur": "stoneCool", "Site B": "siteB", "Tunnels haut": "tunnel", "Tunnels": "tunnel", "Portes B": "tunnel",
}
WALL_THEME = {"sand": "plasterWarm", "stoneWarm": "plasterWarm", "siteA": "plasterOchre", "stoneCool": "plasterCool", "siteB": "concrete", "tunnel": "tunnelStone"}
COLORS = {  # stylized, readable palette (linear RGB), roughness
    "sand": ((0.62, 0.50, 0.34), 0.9), "stoneWarm": ((0.55, 0.45, 0.35), 0.85), "siteA": ((0.66, 0.52, 0.30), 0.85),
    "stoneCool": ((0.42, 0.42, 0.42), 0.85), "siteB": ((0.36, 0.40, 0.42), 0.85), "tunnel": ((0.24, 0.22, 0.21), 0.95),
    "plasterWarm": ((0.80, 0.68, 0.52), 0.9), "plasterOchre": ((0.78, 0.55, 0.30), 0.9), "plasterCool": ((0.70, 0.70, 0.68), 0.9),
    "concrete": ((0.52, 0.55, 0.56), 0.9), "tunnelStone": ((0.30, 0.27, 0.25), 0.95),
    "wood": ((0.45, 0.28, 0.14), 0.8), "woodDark": ((0.30, 0.18, 0.09), 0.8), "metal": ((0.25, 0.27, 0.28), 0.45),
    "building": ((0.66, 0.58, 0.48), 0.9), "buildingB": ((0.56, 0.52, 0.48), 0.9), "buildingC": ((0.72, 0.62, 0.46), 0.9), "roof": ((0.30, 0.20, 0.16), 0.85),
    "glass": ((0.05, 0.07, 0.09), 0.15), "frame": ((0.22, 0.15, 0.10), 0.7), "lamp": ((1.0, 0.75, 0.45), 0.4), "awning": ((0.55, 0.16, 0.10), 0.9), "awningB": ((0.12, 0.30, 0.42), 0.9),
    "plantA": ((0.85, 0.35, 0.12), 0.7), "plantB": ((0.12, 0.45, 0.80), 0.7), "ground": ((0.18, 0.16, 0.13), 1.0), "trim": ((0.40, 0.30, 0.22), 0.8),
}
MATS = {}
def mat(name):
    if name in MATS:
        return MATS[name]
    m = bpy.data.materials.new("MAT_Citadelle_" + name)
    m.use_nodes = True
    bsdf = next(n for n in m.node_tree.nodes if n.type == "BSDF_PRINCIPLED")
    col, rough = COLORS[name]
    bsdf.inputs["Base Color"].default_value = (*col, 1.0)
    bsdf.inputs["Roughness"].default_value = rough
    if name == "metal":
        bsdf.inputs["Metallic"].default_value = 0.8
    if name == "lamp":
        key = "Emission Color" if "Emission Color" in bsdf.inputs else "Emission"
        bsdf.inputs[key].default_value = (1.0, 0.72, 0.4, 1.0)
        if "Emission Strength" in bsdf.inputs:
            bsdf.inputs["Emission Strength"].default_value = 6.0
    MATS[name] = m
    return m

def world(x, y):
    """map cell coords (x right, y south) -> Blender (X east, Y north)"""
    return x * S, (H - y) * S

def box(name, x0, y0, x1, y1, z0, z1, material, bevel=0.04, parent=None):
    """axis-aligned block from map rect [x0,x1) x [y0,y1) (cells), heights in meters"""
    ax, ay = world(x0, y1)
    bx, by = world(x1, y0)
    me = bpy.data.meshes.new(name)
    bm = bmesh.new()
    bmesh.ops.create_cube(bm, size=1.0)
    for v in bm.verts:
        v.co.x = ax + (v.co.x + 0.5) * (bx - ax)
        v.co.y = ay + (v.co.y + 0.5) * (by - ay)
        v.co.z = z0 + (v.co.z + 0.5) * (z1 - z0)
    # world-space box projection UVs (1 UV unit = 2 m) so tiling textures line up across blocks
    uv = bm.loops.layers.uv.new("UVMap")
    bm.normal_update()
    for f in bm.faces:
        n = f.normal
        ax_ = max(range(3), key=lambda k: abs(n[k]))
        for lp in f.loops:
            co = lp.vert.co
            u, v = (co.y, co.z) if ax_ == 0 else (co.x, co.z) if ax_ == 1 else (co.x, co.y)
            lp[uv].uv = (u / 2.0, v / 2.0)
    bm.to_mesh(me)
    bm.free()
    ob = bpy.data.objects.new(name, me)
    bpy.context.collection.objects.link(ob)
    me.materials.append(mat(material))
    if bevel > 0:
        md = ob.modifiers.new("Bevel", "BEVEL")
        md.width = bevel
        md.segments = 2
        md.limit_method = "ANGLE"
    if parent:
        ob.parent = parent
    return ob

def greedy(cells):
    """merge a set of (x, y) cells into rectangles (x0, y0, x1, y1)"""
    cells = set(cells)
    rects = []
    while cells:
        x, y = min(cells, key=lambda c: (c[1], c[0]))
        x1 = x
        while (x1 + 1, y) in cells:
            x1 += 1
        y1 = y
        while all((xx, y1 + 1) in cells for xx in range(x, x1 + 1)):
            y1 += 1
        for yy in range(y, y1 + 1):
            for xx in range(x, x1 + 1):
                cells.discard((xx, yy))
        rects.append((x, y, x1 + 1, y1 + 1))
    return rects

def collection(name):
    c = bpy.data.collections.new(name)
    scene.collection.children.link(c)
    return c

def in_rects(x, y, rects):
    return any(r[0] <= x < r[0] + r[2] and r[1] <= y < r[1] + r[3] for r in rects)

# ---------- floors (one material per theme, greedy merged)
col = collection("Floors")
bpy.context.view_layer.active_layer_collection = bpy.context.view_layer.layer_collection.children["Floors"]
by_theme = {}
for y in range(H):
    for x in range(W):
        if is_open(x, y):
            by_theme.setdefault(THEME.get(area_of(x, y), "sand"), []).append((x, y))
for th, cells in by_theme.items():
    for i, (x0, y0, x1, y1) in enumerate(greedy(cells)):
        box(f"FLR_{th}_{i:03d}", x0, y0, x1, y1, -0.3, 0.0, th, bevel=0.0)

# ---------- walls: closed non-box cells touching the playable space
bpy.context.view_layer.active_layer_collection = bpy.context.view_layer.layer_collection.children[collection("Walls").name]
boxes = L["boxes"]
wall_cells = {}
for y in range(H):
    for x in range(W):
        if is_open(x, y) or in_rects(x, y, boxes):
            continue
        neigh = [(x + dx, y + dy) for dx in (-1, 0, 1) for dy in (-1, 0, 1) if (dx or dy) and is_open(x + dx, y + dy)]
        if neigh:
            th = THEME.get(area_of(*neigh[0]), "sand")
            wall_cells.setdefault(WALL_THEME[th], []).append((x, y))
for th, cells in wall_cells.items():
    for i, (x0, y0, x1, y1) in enumerate(greedy(cells)):
        h = WALL_H + (0.6 if (x0 * 7 + y0 * 3) % 5 == 0 else 0.0)  # slight height variety breaks the flat skyline
        box(f"WAL_{th}_{i:03d}", x0, y0, x1, y1, -0.3, h, th, bevel=0.05)
        # top trim (coping) for a finished look
        box(f"WAL_{th}_{i:03d}_cap", x0, y0, x1, y1, h, h + 0.15, "trim", bevel=0.03)

# ---------- gates over the three chokepoints (wall pairs in the layout)
bpy.context.view_layer.active_layer_collection = bpy.context.view_layer.layer_collection.children[collection("Gates").name]
walls = L["walls"]
for gi in range(0, min(len(walls), 6), 2):
    a, b = walls[gi], walls[gi + 1]
    if a[1] != b[1]:
        continue
    gx0, gx1, gy0, gy1 = a[0] + a[2], b[0], a[1], a[1] + a[3]
    box(f"GATE_{gi // 2}_lintel", a[0], gy0, b[0] + b[2], gy1, 3.1, WALL_H + 0.4, "plasterWarm", bevel=0.05)
    box(f"GATE_{gi // 2}_beam", gx0, gy0 - 0.1, gx1, gy1 + 0.1, 2.9, 3.1, "woodDark", bevel=0.02)

# ---------- cover: crate stacks and low walls
bpy.context.view_layer.active_layer_collection = bpy.context.view_layer.layer_collection.children[collection("Cover").name]
for i, r in enumerate(boxes):
    x0, y0, x1, y1 = r[0], r[1], r[0] + r[2], r[1] + r[3]
    big = r[2] * r[3] >= 8
    if r[1] in (83, 17):  # spawn screens: stone walls
        box(f"COV_{i:02d}_wall", x0, y0, x1, y1, 0, 2.4, "plasterCool" if r[1] == 17 else "plasterWarm", bevel=0.04)
        continue
    box(f"COV_{i:02d}_base", x0, y0, x1, y1, 0, CRATE_H, "wood", bevel=0.03)
    box(f"COV_{i:02d}_top", x0 + 0.15, y0 + 0.15, x1 - (0.6 if big else 0.15), y1 - 0.15, CRATE_H, CRATE_H * 2, "wood" if i % 2 else "woodDark", bevel=0.03)
    # metal straps for silhouette detail
    box(f"COV_{i:02d}_strap", x0 - 0.02, y0 + (y1 - y0) * 0.45, x1 + 0.02, y0 + (y1 - y0) * 0.55, 0.05, CRATE_H - 0.05, "metal", bevel=0.0)

# ---------- bomb sites
bpy.context.view_layer.active_layer_collection = bpy.context.view_layer.layer_collection.children[collection("Sites").name]
for site, r in L["plant"].items():
    box(f"PLANT_{site}", r[0], r[1], r[0] + r[2], r[1] + r[3], 0.0, 0.02, "plant" + site, bevel=0.0)
    cx, cy = world(r[0] + r[2] / 2, r[1] + r[3] / 2)
    bpy.ops.object.text_add(location=(cx, cy, 0.03))
    t = bpy.context.object
    t.data.body = site
    t.data.size = 5.0
    t.data.align_x = "CENTER"
    t.data.align_y = "CENTER"
    t.data.extrude = 0.005
    t.name = f"PLANT_{site}_letter"
    t.data.materials.append(mat("plant" + site))
    bpy.ops.object.convert(target="MESH")


# ---------- environment detail: plinths, windows, lamps, awnings, town blocks behind the walls
bpy.context.view_layer.active_layer_collection = bpy.context.view_layer.layer_collection.children[collection("Detail").name]
wall_rects = []
for th, cells in wall_cells.items():
    wall_rects += [(th, r) for r in greedy(cells)]
def faces_open(x0, y0, x1, y1):
    """sides of a wall rect that touch the playable space: list of (dx, dy)"""
    out = []
    if any(is_open(x, y0 - 1) for x in range(x0, x1)): out.append((0, -1))
    if any(is_open(x, y1) for x in range(x0, x1)): out.append((0, 1))
    if any(is_open(x0 - 1, y) for y in range(y0, y1)): out.append((-1, 0))
    if any(is_open(x1, y) for y in range(y0, y1)): out.append((1, 0))
    return out
k = 0
for th, (x0, y0, x1, y1) in wall_rects:
    # plinth: darker base band all around
    box(f"DET_plinth_{k}", x0 - 0.06, y0 - 0.06, x1 + 0.06, y1 + 0.06, -0.3, 0.55, "trim", bevel=0.02)
    length = max(x1 - x0, y1 - y0)
    if th == "tunnelStone" or length < 5:
        k += 1; continue
    for (dx, dy) in faces_open(x0, y0, x1, y1):
        horizontal = dy != 0
        span = (x0, x1) if horizontal else (y0, y1)
        for c in range(span[0] + 2, span[1] - 2, 5):
            if horizontal:
                fy = y0 - 0.1 if dy < 0 else y1
                box(f"DET_win_{k}_{c}", c, fy, c + 1.4, fy + 0.1, 2.3, 3.7, "frame", bevel=0.01)
                box(f"DET_glass_{k}_{c}", c + 0.12, fy - 0.01, c + 1.28, fy + 0.11, 2.42, 3.58, "glass", bevel=0.0)
                if (c + k) % 3 == 0:
                    box(f"DET_lamp_{k}_{c}", c + 2.4, fy - 0.15 if dy < 0 else fy, c + 2.7, fy + 0.15 if dy < 0 else fy + 0.25, 3.0, 3.35, "lamp", bevel=0.01)
            else:
                fx = x0 - 0.1 if dx < 0 else x1
                box(f"DET_win_{k}_{c}", fx, c, fx + 0.1, c + 1.4, 2.3, 3.7, "frame", bevel=0.01)
                box(f"DET_glass_{k}_{c}", fx - 0.01, c + 0.12, fx + 0.11, c + 1.28, 2.42, 3.58, "glass", bevel=0.0)
                if (c + k) % 3 == 0:
                    box(f"DET_lamp_{k}_{c}", fx - 0.15 if dx < 0 else fx, c + 2.4, fx + 0.15 if dx < 0 else fx + 0.25, c + 2.7, 3.0, 3.35, "lamp", bevel=0.01)
    k += 1
# awnings over the three gates (above head height, never blocks a line of sight used by the sim at 1.6 m)
for gi in range(0, min(len(walls), 6), 2):
    a, b = walls[gi], walls[gi + 1]
    if a[1] != b[1]:
        continue
    box(f"DET_awning_{gi}", a[0] - 1, a[1] - 1.2, b[0] + b[2] + 1, a[1], 3.3, 3.45, "awning" if gi % 4 == 0 else "awningB", bevel=0.02)
# town blocks: closed cells away from the playable space become buildings 7-13 m high
near = set()
for (_, (x0, y0, x1, y1)) in wall_rects:
    for y in range(y0, y1):
        for x in range(x0, x1):
            near.add((x, y))
town = [(x, y) for y in range(-6, H + 6) for x in range(-6, W + 6)
        if not is_open(x, y) and (x, y) not in near and not in_rects(x, y, boxes)
        and not any(is_open(x + dx, y + dy) for dx in (-2, -1, 0, 1, 2) for dy in (-2, -1, 0, 1, 2))]
def chunks(rects, m=9):
    for (x0, y0, x1, y1) in rects:
        for yy in range(y0, y1, m):
            for xx in range(x0, x1, m):
                yield (xx, yy, min(xx + m, x1), min(yy + m, y1))
for i, (x0, y0, x1, y1) in enumerate(chunks(greedy(town))):
    hsh = (x0 * 73856093 ^ y0 * 19349663) & 0xffff
    h = 7.0 + (hsh % 7)
    m_ = ("building", "buildingB", "buildingC")[hsh % 3]
    box(f"TOWN_{i:03d}", x0, y0, x1, y1, -0.3, h, m_, bevel=0.06)
    box(f"TOWN_{i:03d}_parapet", x0, y0, x1, y1, h, h + 0.35, "trim", bevel=0.03)
    box(f"TOWN_{i:03d}_roof", x0 + 0.3, y0 + 0.3, x1 - 0.3, y1 - 0.3, h, h + 0.12, "roof", bevel=0.0)
    if (x1 - x0) >= 4 and (y1 - y0) >= 4:
        box(f"TOWN_{i:03d}_ac", x0 + 1, y0 + 1, x0 + 2.4, y0 + 2.2, h + 0.12, h + 1.0, "metal", bevel=0.03)
        if hsh % 2:
            box(f"TOWN_{i:03d}_chimney", x1 - 2, y1 - 2, x1 - 1.2, y1 - 1.2, h, h + 2.2, "plasterCool", bevel=0.03)
    # window rows on the town facades
    for fl in range(1, int(h // 3)):
        z = fl * 3.0
        for c in range(x0, x1 - 1, 3):
            box(f"TOWN_{i:03d}_w{fl}_{c}", c + 0.6, y0 - 0.06, c + 1.8, y0 + 0.02, z, z + 1.4, "glass", bevel=0.0)
            box(f"TOWN_{i:03d}_v{fl}_{c}", c + 0.6, y1 - 0.02, c + 1.8, y1 + 0.06, z, z + 1.4, "glass", bevel=0.0)

# ---------- join small parts (fewer draw calls in Unity): one object per town building and per detailed wall
import re
def join_groups(pattern):
    groups = {}
    for ob in list(bpy.data.objects):
        m = re.match(pattern, ob.name)
        if m and ob.type == "MESH":
            groups.setdefault(m.group(1), []).append(ob)
    for key, obs in groups.items():
        if len(obs) < 2:
            continue
        for ob in obs:
            for md in list(ob.modifiers):
                with bpy.context.temp_override(object=ob, active_object=ob):
                    bpy.ops.object.modifier_apply(modifier=md.name)
        with bpy.context.temp_override(active_object=obs[0], object=obs[0], selected_objects=obs, selected_editable_objects=obs):
            bpy.ops.object.join()
        obs[0].name = key
join_groups(r"^(TOWN_\d+)")
join_groups(r"^DET_(?:plinth|win|glass|lamp)_(\d+)")
for ob in bpy.data.objects:
    m = re.match(r"^(\d+)$", ob.name)
    if m:
        ob.name = "DET_" + m.group(1)

# ---------- ground outside the playable space
bpy.context.view_layer.active_layer_collection = bpy.context.view_layer.layer_collection.children[collection("Ground").name]
box("GROUND", -40, -40, W + 40, H + 40, -0.6, -0.31, "ground", bevel=0.0)

# ---------- spawn markers for Unity (empties, not rendered)
bpy.context.view_layer.active_layer_collection = bpy.context.view_layer.layer_collection.children[collection("Markers").name]
for name, v in L["spots"].items():
    x, y = world(v[0], v[1])
    e = bpy.data.objects.new("SPOT_" + name, None)
    e.location = (x, y, 0)
    e.empty_display_size = 0.5
    bpy.context.collection.objects.link(e)

# ---------- stats + export
tris = 0
for ob in scene.objects:
    if ob.type == "MESH":
        dg = bpy.context.evaluated_depsgraph_get()
        me = ob.evaluated_get(dg).to_mesh()
        me.calc_loop_triangles()
        tris += len(me.loop_triangles)
        ob.evaluated_get(dg).to_mesh_clear()
print(f"CITADELLE objects={len(scene.objects)} triangles={tris} materials={len(MATS)}")
bpy.ops.wm.save_as_mainfile(filepath=os.path.abspath(os.path.join(OUT, "citadelle.blend")))
bpy.ops.export_scene.fbx(filepath=os.path.abspath(os.path.join(OUT, "citadelle.fbx")), use_selection=False, object_types={"MESH", "EMPTY"},
                         apply_unit_scale=True, apply_scale_options="FBX_SCALE_UNITS", axis_forward="-Z", axis_up="Y",
                         use_mesh_modifiers=True, mesh_smooth_type="FACE", path_mode="COPY", embed_textures=False)

# ---------- preview renders
if RENDER:
    world_ = bpy.data.worlds.new("World")
    scene.world = world_
    world_.use_nodes = True
    world_.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.65, 0.8, 1)
    world_.node_tree.nodes["Background"].inputs[1].default_value = 0.6
    sun = bpy.data.objects.new("Sun", bpy.data.lights.new("Sun", "SUN"))
    sun.data.energy = 4.0
    sun.data.angle = math.radians(3)
    sun.rotation_euler = (math.radians(50), 0, math.radians(35))
    scene.collection.objects.link(sun)
    try:
        scene.render.engine = "BLENDER_EEVEE_NEXT" if "BLENDER_EEVEE_NEXT" in bpy.types.RenderSettings.bl_rna.properties["engine"].enum_items.keys() else "BLENDER_EEVEE"
    except Exception:
        scene.render.engine = "BLENDER_WORKBENCH"
    if len(sys.argv) and "--cycles" in argv:
        scene.render.engine = "CYCLES"
        scene.cycles.samples = 32
        scene.cycles.use_denoising = True
    scene.render.resolution_x, scene.render.resolution_y = 1600, 1000
    scene.view_settings.view_transform = "AgX" if "AgX" in [v.identifier for v in scene.view_settings.bl_rna.properties["view_transform"].enum_items] else "Filmic"
    cam = bpy.data.objects.new("Cam", bpy.data.cameras.new("Cam"))
    scene.collection.objects.link(cam)
    scene.camera = cam
    from mathutils import Vector

    def P(x, y, z=0.0):  # engine grid coords -> Blender metres
        return Vector((x * S, (H - y) * S, z))

    shots = {  # name: (camera position, look-at target, lens) ; None lens = ortho top view
        "top": (P(W / 2, H / 2, 160), P(W / 2, H / 2), None),
        "persp_A": (P(46, 44, 26), P(24, 18, 0), 22),       # from short/ramp side toward A site
        "persp_mid": (P(50, 72, 9), P(50, 30, 1.5), 22),   # T-side view down mid
        "persp_B": (P(86, 50, 22), P(76, 18, 0), 22),      # from B tunnels toward B site
        "persp_long": (P(18, 72, 10), P(17, 28, 1.5), 22), # down the long toward A
    }
    for name, (loc, target, lens) in shots.items():
        cam.location = loc
        if lens is None:
            cam.rotation_euler = (0, 0, 0)
            cam.data.type = "ORTHO"
            cam.data.ortho_scale = W * S * 1.04
            scene.render.resolution_x, scene.render.resolution_y = 1400, 1400
        else:
            cam.rotation_euler = (target - loc).to_track_quat("-Z", "Y").to_euler()
            cam.data.type = "PERSP"
            cam.data.lens = lens
            scene.render.resolution_x, scene.render.resolution_y = 1600, 1000
        cam.data.clip_end = 1000
        scene.render.filepath = os.path.abspath(os.path.join(OUT, f"citadelle_{name}.png"))
        bpy.ops.render.render(write_still=True)
    print("CITADELLE renders done")
