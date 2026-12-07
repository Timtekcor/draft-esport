"""ClutchDeck — personnage réaliste : corps MakeHuman (CC0, via l'extension MPFB2) sur le squelette du jeu.

Usage (Blender 5.3, extension MPFB2 installée ; PAS de --factory-startup, l'extension doit être chargée) :
  blender -b --python build_character_real.py -- corsaires
  blender -b --python build_character_real.py -- sentinelles
puis, comme avant :  blender -b --factory-startup --python build_anims.py -- <camp>   (anims d'arme + export FBX)

Méthode (reconstructible, aucune étape manuelle) :
  1. On part du fichier stylisé <camp>_stylise.blend (copie de sauvegarde) : squelette Quaternius « Armature »
     et ses 31 actions (Universal Animation Library CC0 + anims d'arme). Le maillage stylisé est retiré.
  2. MPFB2 construit un homme MakeHuman : proxy « male_muscle_13290 » (maillage jeu), yeux low-poly, combinaison
     male_worksuit01 et chaussures shoes01 (CC0), peau MakeHuman, rig « game_engine » avec ses poids.
  3. Mise à l'échelle 1,80 m, faces du corps cachées sous les vêtements supprimées.
  4. Le rig MakeHuman est posé os par os dans la direction des os du squelette du jeu (pose T), la pose est
     appliquée au maillage : le corps MakeHuman est alors dans la pose de repos du jeu.
  5. Les articulations du squelette du jeu sont déplacées sur celles de MakeHuman (orientation des os conservée :
     les animations locales restent valables) ; les groupes de sommets MakeHuman portent déjà les noms du jeu.
  6. Couleurs d'équipe : combinaison recolorée (luminance x teinte), équipement original par script
     (porte-plaques/casque/genouillères pour les Sentinelles, chest-rig/bandeau/foulard pour les Corsaires).
  7. Fusion en un maillage CHR_<Camp>, triangulé, 4 influences, AO cuite dans les couleurs de sommets.
"""
import bpy, bmesh, addon_utils, os, sys, json, math, shutil
import numpy as np
from mathutils import Vector, Matrix, Quaternion
from mathutils.bvhtree import BVHTree

TEAM = sys.argv[sys.argv.index("--") + 1] if "--" in sys.argv else "corsaires"
ROOT = r"C:\Users\timot\Desktop\Timclaude\clutchdeck-assets"
CH = os.path.join(ROOT, "characters")
REPORT = {"team": TEAM}
def log(*a): print("[CD]", *a, flush=True)

CFG = {
    "corsaires": {"name": "Corsaires", "skin": "middleage_caucasian_male/middleage_caucasian_male.mhmat",
                  "race": {"asian": 0.05, "caucasian": 0.75, "african": 0.2}, "muscle": 0.65, "weight": 0.55,
                  "suit": (118, 108, 74), "shoes": (96, 70, 46), "shirt": (72, 62, 50)},
    "sentinelles": {"name": "Sentinelles", "skin": "young_caucasian_male/young_caucasian_male.mhmat",
                    "race": {"asian": 0.15, "caucasian": 0.7, "african": 0.15}, "muscle": 0.75, "weight": 0.5,
                    "suit": (62, 76, 92), "shoes": (30, 30, 32), "shirt": (40, 43, 47)},
}[TEAM]
NAME = CFG["name"]

def select_only(objs, active=None):
    bpy.ops.object.select_all(action="DESELECT")
    for o in objs: o.select_set(True)
    bpy.context.view_layer.objects.active = active or objs[0]

def srgb_to_lin(c):
    c = c / 255.0
    return c / 12.92 if c <= 0.04045 else ((c + 0.055) / 1.055) ** 2.4

def tri_count(o):
    me = o.data; me.calc_loop_triangles(); return len(me.loop_triangles)

# --------------------------------------------------------------- 1. fichier source : squelette + actions
src_blend = os.path.join(CH, f"{TEAM}.blend"); styl_blend = os.path.join(CH, f"{TEAM}_stylise.blend")
for ext in (".blend", ".fbx"):
    a, b = os.path.join(CH, TEAM + ext), os.path.join(CH, TEAM + "_stylise" + ext)
    if not os.path.exists(b) and os.path.exists(a): shutil.copy2(a, b)
for png in ("face", "profil", "troisquarts"):
    a, b = os.path.join(CH, f"{TEAM}_{png}.png"), os.path.join(CH, f"{TEAM}_{png}_stylise.png")
    if not os.path.exists(b) and os.path.exists(a): shutil.copy2(a, b)
bpy.ops.wm.open_mainfile(filepath=styl_blend)
addon_utils.enable("bl_ext.user_default.mpfb", default_set=True)
from bl_ext.user_default.mpfb.services.humanservice import HumanService

arm = bpy.data.objects["Armature"]
for o in list(bpy.data.objects):
    if o.type == "MESH" and o.name.startswith("CHR_"):
        bpy.data.objects.remove(o, do_unlink=True)
ad = arm.animation_data or arm.animation_data_create(); ad.action = None
for pb in arm.pose.bones: pb.matrix_basis = Matrix.Identity(4)
bpy.context.view_layer.update()
QREST = {b.name: (b.head_local.copy(), b.tail_local.copy()) for b in arm.data.bones}

# --------------------------------------------------------------- 2. humain MakeHuman
info = HumanService._create_default_human_info_dict()
info["phenotype"].update({"gender": 1.0, "age": 0.5, "muscle": CFG["muscle"], "weight": CFG["weight"], "height": 0.55, "proportions": 0.7})
info["phenotype"]["race"] = CFG["race"]
info["rig"] = "game_engine"
info["eyes"] = "low-poly/low-poly.mhclo"; info["eyes_material_type"] = "GAMEENGINE"
info["proxy"] = "male_muscle_13290/male_muscle_13290.proxy"
info["clothes"] = ["male_worksuit01/male_worksuit01.mhclo", "shoes01/shoes01.mhclo"]
info["clothes_material_type"] = "GAMEENGINE"
info["skin_mhmat"] = CFG["skin"]; info["skin_material_type"] = "GAMEENGINE"
st = HumanService.get_default_deserialization_settings(); st["subdiv_levels"] = 0
basemesh = HumanService.deserialize_from_dict(info, st)
rig = basemesh.parent
parts = [o for o in rig.children if o.type == "MESH" and o is not basemesh]
proxy = [o for o in parts if "male_muscle" in o.name][0]
suit = [o for o in parts if "worksuit" in o.name][0]
shoes = [o for o in parts if "shoes" in o.name][0]
eyes = [o for o in parts if "low-poly" in o.name][0]
log("MH parts", [o.name for o in parts])

# images MakeHuman (diffuse / normal) lues dans les matériaux GAMEENGINE
def mh_images(o):
    d = {}
    for m in o.data.materials:
        if not m or not m.node_tree: continue
        for n in m.node_tree.nodes:
            if n.type == "TEX_IMAGE" and n.image:
                fp = bpy.path.abspath(n.image.filepath).lower()
                d["normal" if "normal" in fp else "diffuse"] = n.image
    return d
IMG = {o: mh_images(o) for o in parts}

# --------------------------------------------------------------- 3. échelle 1,80 m, faces cachées supprimées
top = max((proxy.matrix_world @ v.co).z for v in proxy.data.vertices)
s = 1.80 / top
REPORT["mh_height_raw"] = round(top, 3)
rig.scale = (s, s, s)
select_only([rig] + list(rig.children), rig)
bpy.ops.object.transform_apply(location=True, rotation=True, scale=True)
bpy.data.objects.remove(basemesh, do_unlink=True)
for o in parts:
    for m in list(o.modifiers):
        if m.type == "MASK":
            select_only([o]); bpy.ops.object.modifier_apply(modifier=m.name)
    if o.data.shape_keys:
        select_only([o]); bpy.ops.object.shape_key_remove(all=True)
REPORT["tris_body_after_masks"] = tri_count(proxy)

# --------------------------------------------------------------- 4. pose MakeHuman -> pose de repos du jeu
def qname(mh): return {"head": "Head", "Root": None}.get(mh, mh)
order = []
def walk(b):
    order.append(b.name)
    for c in b.children: walk(c)
for b in rig.data.bones:
    if b.parent is None: walk(b)
select_only([rig]); bpy.ops.object.mode_set(mode="POSE")
for name in order:
    q = qname(name)
    if q is None or q not in QREST: continue
    pb = rig.pose.bones[name]
    cur = (pb.tail - pb.head)
    h, t = QREST[q]; tgt = (t - h)
    if cur.length < 1e-6 or tgt.length < 1e-6: continue
    rot = cur.normalized().rotation_difference(tgt.normalized()).to_matrix().to_4x4()
    hd = pb.head.copy()
    pb.matrix = Matrix.Translation(hd) @ rot @ Matrix.Translation(-hd) @ pb.matrix
    bpy.context.view_layer.update()
bpy.ops.object.mode_set(mode="OBJECT")
MHPOSED = {qname(pb.name): (pb.head.copy(), pb.tail.copy()) for pb in rig.pose.bones if qname(pb.name)}
for o in parts:
    for m in list(o.modifiers):
        if m.type == "ARMATURE":
            select_only([o]); bpy.ops.object.modifier_apply(modifier=m.name)
    o.parent = None
    o.matrix_world = o.matrix_world.copy()
bpy.data.objects.remove(rig, do_unlink=True)

# --------------------------------------------------------------- 5. articulations du jeu sur celles de MakeHuman
select_only([arm]); bpy.ops.object.mode_set(mode="EDIT")
eb = arm.data.edit_bones
for e in eb: e.use_connect = False
delta = {}
def shift_of(name):
    if name in delta: return delta[name]
    e = eb[name]
    if name in MHPOSED:
        d = MHPOSED[name][0] - e.head
    elif e.parent is not None:
        d = shift_of(e.parent.name)
        if "leaf" in name and e.parent.name in MHPOSED:   # bout de doigt / orteil : au bout de l'os parent MakeHuman
            d = MHPOSED[e.parent.name][1] - e.head
    else:
        d = Vector()
    delta[name] = d; return d
for e in eb: shift_of(e.name)
for e in eb:
    if e.name == "root": continue
    roll = e.roll; v = e.tail - e.head
    e.head = e.head + delta[e.name]; e.tail = e.head + v; e.roll = roll
bpy.ops.object.mode_set(mode="OBJECT")
REPORT["joint_shift_cm"] = {k: round(v.length * 100, 1) for k, v in delta.items() if k in ("pelvis", "Head", "hand_r", "foot_l", "upperarm_l", "calf_r")}

qbones = {b.name for b in arm.data.bones}
for o in parts:
    for g in list(o.vertex_groups):
        n = qname(g.name)
        if n is None or n not in qbones: o.vertex_groups.remove(g)
        elif n != g.name: g.name = n

# --------------------------------------------------------------- 6. matériaux et couleurs d'équipe
def recolor(img, rgb, name, shirt=None):
    """Luminance du tissu x teinte d'équipe (garde plis, coutures, usure). Les zones blanches unies (le t-shirt
    de la combinaison) prennent une seconde couleur."""
    w, h = img.size; px = np.array(img.pixels[:], dtype=np.float32).reshape(-1, 4)
    rgbp = px[:, :3]; lum = rgbp @ np.array([0.2126, 0.7152, 0.0722], dtype=np.float32)
    mx, mn = rgbp.max(1), rgbp.min(1); sat = (mx - mn) / (mx + 1e-4)
    white = (sat < 0.12) & (lum > 0.55)
    cloth = (~white) & (lum > 0.02)
    ref = float(np.percentile(lum[cloth], 60)) if cloth.any() else 0.5
    k = np.clip(lum / max(ref, 1e-4), 0, 1.6)
    tint = np.array([c / 255.0 for c in rgb], dtype=np.float32)   # pixels d'une image 8 bits = valeurs sRGB
    out = px.copy(); out[:, :3] = k[:, None] * tint[None, :]
    if shirt is not None:
        st_ = np.array([c / 255.0 for c in shirt], dtype=np.float32)
        out[white, :3] = st_[None, :] * (0.92 + 0.08 * (lum[white, None] / max(1e-4, lum[white].max())))
    im = bpy.data.images.new(name, w, h, alpha=False); im.pixels[:] = out.ravel()
    im.filepath_raw = os.path.join(CH, name + ".png"); im.file_format = "PNG"; im.save()
    return im

def principled(name, diffuse, normal=None, rough=0.8, closest=False):
    m = bpy.data.materials.new(name); m.use_nodes = True; nt = m.node_tree
    bsdf = nt.nodes.get("Principled BSDF"); bsdf.inputs["Roughness"].default_value = rough
    t = nt.nodes.new("ShaderNodeTexImage"); t.image = diffuse; t.interpolation = "Closest" if closest else "Linear"
    nt.links.new(t.outputs["Color"], bsdf.inputs["Base Color"])
    if normal is not None:
        n = nt.nodes.new("ShaderNodeTexImage"); n.image = normal; n.image.colorspace_settings.name = "Non-Color"
        nm = nt.nodes.new("ShaderNodeNormalMap"); nt.links.new(n.outputs["Color"], nm.inputs["Color"]); nt.links.new(nm.outputs["Normal"], bsdf.inputs["Normal"])
    return m

for mt in list(bpy.data.materials):   # anciens matériaux stylisés du même nom
    if mt.name.startswith(f"MAT_{NAME}_"): bpy.data.materials.remove(mt)
MAT_SKIN = principled(f"MAT_{NAME}_Skin", IMG[proxy]["diffuse"], IMG[proxy].get("normal"), rough=0.55)
MAT_EYES = principled(f"MAT_{NAME}_Eyes", IMG[eyes]["diffuse"], rough=0.2)
MAT_SUIT = principled(f"MAT_{NAME}_Suit", recolor(IMG[suit]["diffuse"], CFG["suit"], f"TEX_Suit_{NAME}", shirt=CFG["shirt"]), IMG[suit].get("normal"), rough=0.85)
MAT_SHOES = principled(f"MAT_{NAME}_Shoes", recolor(IMG[shoes]["diffuse"], CFG["shoes"], f"TEX_Shoes_{NAME}"), IMG[shoes].get("normal"), rough=0.6)

# palette de l'équipement (atlas 4x4, une case par couleur)
GEAR_PAL = {"black": (24, 24, 26), "charcoal": (44, 46, 50), "olive": (86, 90, 58), "coyote": (128, 106, 76),
            "rust": (150, 70, 36), "khaki": (140, 128, 96), "slate": (58, 72, 88), "teal": (24, 150, 140),
            "strap": (34, 34, 36), "metal": (90, 92, 96), "sand": (164, 142, 104), "grey": (100, 102, 104)}
GP = list(GEAR_PAL)
def make_palette():
    size = 128; cell = 32; img = bpy.data.images.new(f"TEX_Gear_{NAME}", size, size, alpha=False)
    px = np.zeros((size, size, 4), dtype=np.float32); px[..., 3] = 1
    for i, n in enumerate(GP):
        cx, cy = i % 4, i // 4
        px[size - (cy + 1) * cell:size - cy * cell, cx * cell:(cx + 1) * cell, :3] = [c / 255.0 for c in GEAR_PAL[n]]
    img.pixels[:] = px.ravel(); img.filepath_raw = os.path.join(CH, f"TEX_Gear_{NAME}.png"); img.file_format = "PNG"; img.save()
    return img
MAT_GEAR = principled(f"MAT_{NAME}_Gear", make_palette(), rough=0.7, closest=True)
def cell_uv(n): i = GP.index(n); return ((i % 4 + 0.5) / 4, 1 - (i // 4 + 0.5) / 4)

def set_mat(o, mat):
    o.data.materials.clear(); o.data.materials.append(mat)
    for p in o.data.polygons: p.material_index = 0
set_mat(proxy, MAT_SKIN); set_mat(eyes, MAT_EYES); set_mat(suit, MAT_SUIT); set_mat(shoes, MAT_SHOES)

# --------------------------------------------------------------- 7. équipement original (rigide, biseauté)
B = {n: arm.data.bones[n].head_local.copy() for n in ("pelvis", "spine_01", "spine_02", "spine_03", "neck_01", "Head", "upperarm_l", "upperarm_r", "calf_l", "calf_r", "thigh_l")}
B["head_tail"] = arm.data.bones["Head"].tail_local.copy()
dg = bpy.context.evaluated_depsgraph_get()
def bvh_of(objs):
    verts, polys = [], []
    for o in objs:
        off = len(verts); verts += [o.matrix_world @ v.co for v in o.data.vertices]
        polys += [[off + i for i in p.vertices] for p in o.data.polygons]
    return BVHTree.FromPolygons(verts, polys)
BODY = bvh_of([proxy, suit])
HEADV = [proxy.matrix_world @ v.co for v in proxy.data.vertices if any(g.weight > 0.5 and proxy.vertex_groups[g.group].name in ("Head",) for g in v.groups)]
hmin = Vector((min(v.x for v in HEADV), min(v.y for v in HEADV), min(v.z for v in HEADV)))
hmax = Vector((max(v.x for v in HEADV), max(v.y for v in HEADV), max(v.z for v in HEADV)))
REPORT["head_box"] = [list(map(lambda x: round(x, 3), hmin)), list(map(lambda x: round(x, 3), hmax))]
GEAR = []

def finish(o, color, bone=None, transfer=False, bevel=0.0, smooth_angle=35):
    me = o.data
    if not me.uv_layers: me.uv_layers.new(name="UVMap")
    u = cell_uv(color)
    for l in me.uv_layers[0].data: l.uv = u
    set_mat(o, MAT_GEAR)
    if bevel > 0:
        m = o.modifiers.new("Bevel", "BEVEL"); m.width = bevel; m.segments = 2; m.limit_method = "ANGLE"; m.harden_normals = True
        select_only([o]); bpy.ops.object.modifier_apply(modifier=m.name)
    select_only([o]); bpy.ops.object.shade_smooth()
    try: bpy.ops.object.shade_auto_smooth(angle=math.radians(smooth_angle))
    except Exception: pass
    for m in list(o.modifiers):
        select_only([o]); bpy.ops.object.modifier_apply(modifier=m.name)
    if bone:
        vg = o.vertex_groups.new(name=bone); vg.add(list(range(len(me.vertices))), 1.0, "REPLACE")
    if transfer:
        for g in proxy.vertex_groups:
            if g.name not in o.vertex_groups: o.vertex_groups.new(name=g.name)
        m = o.modifiers.new("DT", "DATA_TRANSFER"); m.object = suit if transfer == "suit" else proxy
        m.use_vert_data = True; m.data_types_verts = {"VGROUP_WEIGHTS"}; m.vert_mapping = "POLYINTERP_NEAREST"
        m.layers_vgroup_select_src = "ALL"; m.layers_vgroup_select_dst = "NAME"
        select_only([o]); bpy.ops.object.modifier_apply(modifier=m.name)
    GEAR.append(o); return o

def shell(name, z0, z1, offset, thick, color, front_only=False, segs=28, rings=8, cy=None, bvh=None):
    """Coque ajustée au torse : cylindre rabattu sur la combinaison par raycast, puis épaissi."""
    bm = bmesh.new(); BODY_ = bvh or BODY
    cy = B["spine_02"].y if cy is None else cy
    rows = []
    for r in range(rings + 1):
        z = z0 + (z1 - z0) * r / rings; row = []
        for k in range(segs):
            a = 2 * math.pi * k / segs; d = Vector((math.sin(a), -math.cos(a), 0))
            origin = Vector((0, cy, z)) + d * 0.6
            hit = BODY_.ray_cast(origin, -d, 1.0)
            p = (hit[0] + d * offset) if hit[0] is not None else Vector((0, cy, z)) + d * 0.2
            row.append(bm.verts.new(p))
        rows.append(row)
    for r in range(rings):
        for k in range(segs):
            a = 2 * math.pi * k / segs
            if front_only and not (math.cos(a) > -0.2): continue   # face avant + flancs seulement
            bm.faces.new((rows[r][k], rows[r][(k + 1) % segs], rows[r + 1][(k + 1) % segs], rows[r + 1][k]))
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    sm = o.modifiers.new("Smooth", "SMOOTH"); sm.factor = 0.6; sm.iterations = 4
    so = o.modifiers.new("Solid", "SOLIDIFY"); so.thickness = thick; so.offset = 1; so.use_even_offset = True
    return o

def box(name, center, size, color, bone, bevel=0.006, rot=(0, 0, 0)):
    bpy.ops.mesh.primitive_cube_add(size=1, location=center, rotation=rot); o = bpy.context.active_object
    o.name = name; o.scale = size; bpy.ops.object.transform_apply(scale=True)
    return finish(o, color, bone=bone, bevel=bevel)

def dome(name, center, radii, z_cut, color, bone, thick=0.012):
    bpy.ops.mesh.primitive_uv_sphere_add(segments=32, ring_count=16, radius=1, location=(0, 0, 0)); o = bpy.context.active_object
    o.name = name
    bm = bmesh.new(); bm.from_mesh(o.data)
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if v.co.z < z_cut], context="VERTS"); bm.to_mesh(o.data); bm.free()
    o.scale = radii; o.location = center; bpy.ops.object.transform_apply(location=True, scale=True)
    so = o.modifiers.new("Solid", "SOLIDIFY"); so.thickness = thick; so.offset = 1
    return finish(o, color, bone=bone)

HEADBVH = bvh_of([proxy])
eye_z = sum(((eyes.matrix_world @ v.co).z for v in eyes.data.vertices)) / len(eyes.data.vertices)
REPORT["eye_z"] = round(eye_z, 3)

def head_shell(name, offset, thick, brow, nape, color, lat0=-40):
    """Coiffe ajustée au crâne : rayons depuis le centre de la tête, points posés sur la peau + offset.
    Bord avant au-dessus des sourcils (eye_z + brow), bord arrière sur la nuque (eye_z + nape)."""
    c = Vector(((hmin.x + hmax.x) / 2, (hmin.y + hmax.y) / 2 + 0.01, eye_z + 0.02))
    bm = bmesh.new()
    NLON, NLAT = 48, 14
    def surf(la, lo):
        a, b = math.radians(la), math.radians(lo)
        d = Vector((math.cos(a) * math.sin(b), -math.cos(a) * math.cos(b), math.sin(a)))
        hit = HEADBVH.ray_cast(c + d * 0.4, -d, 0.5)
        return ((hit[0] + d * offset) if hit[0] is not None else c + d * 0.1), d
    cols = []
    for j in range(NLON):
        lo = 360.0 * j / NLON; b = math.radians(lo)
        f = math.cos(b)                       # 1 = devant (-Y), -1 = derrière
        cut = eye_z + brow * (f + 1) / 2 + nape * (1 - f) / 2
        lo_lat, hi_lat = float(lat0), 85.0     # bord net : latitude où la surface passe à la hauteur de coupe
        for _ in range(18):
            mid = (lo_lat + hi_lat) / 2
            if surf(mid, lo)[0].z < cut: lo_lat = mid
            else: hi_lat = mid
        col = [bm.verts.new(surf(hi_lat + (88.0 - hi_lat) * i / NLAT, lo)[0]) for i in range(NLAT + 1)]
        cols.append(col)
    for j in range(NLON):
        a_, b_ = cols[j], cols[(j + 1) % NLON]
        for i in range(NLAT): bm.faces.new((a_[i], b_[i], b_[i + 1], a_[i + 1]))
    top = bm.verts.new(surf(90, 0)[0])
    for j in range(NLON): bm.faces.new((cols[j][NLAT], cols[(j + 1) % NLON][NLAT], top))
    bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
    bm.normal_update()
    tf = max(bm.faces, key=lambda f: f.calc_center_median().z)
    if tf.normal.z < 0: bmesh.ops.reverse_faces(bm, faces=bm.faces)   # normales vers l'extérieur
    bmesh.ops.delete(bm, geom=[v for v in bm.verts if not v.link_faces], context="VERTS")
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    o = bpy.data.objects.new(name, me); bpy.context.scene.collection.objects.link(o)
    sm = o.modifiers.new("Smooth", "SMOOTH"); sm.factor = 0.5; sm.iterations = 3
    so = o.modifiers.new("Solid", "SOLIDIFY"); so.thickness = thick; so.offset = 1; so.use_even_offset = True; so.use_rim = True
    return finish(o, color, bone="Head")

waist = B["pelvis"].z + 0.07; chest_top = B["upperarm_l"].z - 0.07
hc = (hmin + hmax) / 2; hr = (hmax - hmin) / 2
if TEAM == "sentinelles":
    finish(shell("GEAR_PlateCarrier", waist + 0.03, chest_top + 0.02, 0.012, 0.03, "charcoal"), "charcoal", transfer="suit")
    for i, x in enumerate((-0.09, -0.03, 0.03, 0.09)):   # poches chargeurs sur le devant
        hit = BODY.ray_cast(Vector((x, -0.6, waist + 0.13)), Vector((0, 1, 0)), 1.0)
        if hit[0] is not None:
            box(f"GEAR_Mag{i}", hit[0] + Vector((0, -0.05, 0)), (0.05, 0.03, 0.09), "slate", "spine_02", bevel=0.005)
    head_shell("GEAR_Helmet", 0.024, 0.012, 0.05, -0.035, "charcoal")
    for side, sx in (("l", 1), ("r", -1)):   # rails latéraux posés sur la coque
        hit = HEADBVH.ray_cast(Vector((sx * 0.5, hc.y, eye_z + 0.035)), Vector((-sx, 0, 0)), 1.0)
        if hit[0] is not None: box(f"GEAR_HelmetRail_{side}", hit[0] + Vector((sx * 0.04, 0, 0)), (0.012, 0.1, 0.028), "slate", "Head", bevel=0.003)
    for side in ("l", "r"):
        k = B["calf_" + side]
        hit = BODY.ray_cast(Vector((k.x, -0.6, k.z)), Vector((0, 1, 0)), 1.0)
        if hit[0] is not None: box(f"GEAR_Kneepad_{side}", hit[0] + Vector((0, -0.012, 0)), (0.085, 0.03, 0.11), "black", "calf_" + side, bevel=0.012)
    patch = BODY.ray_cast(Vector((B["upperarm_l"].x + 0.09, -0.6, B["upperarm_l"].z - 0.03)), Vector((0, 1, 0)), 1.0)
else:
    finish(shell("GEAR_ChestRig", waist + 0.12, chest_top - 0.03, 0.01, 0.022, "coyote", front_only=True), "coyote", transfer="suit")
    for i, x in enumerate((-0.07, 0.0, 0.07)):
        hit = BODY.ray_cast(Vector((x, -0.6, waist + 0.2)), Vector((0, 1, 0)), 1.0)
        if hit[0] is not None:
            box(f"GEAR_Pouch{i}", hit[0] + Vector((0, -0.04, 0)), (0.055, 0.03, 0.08), "khaki", "spine_02", bevel=0.005)
    head_shell("GEAR_Beanie", 0.007, 0.006, 0.045, -0.045, "rust")
    # tour de cou (cache-col) : coque autour du cou, du col au menton
    nk = B["neck_01"]
    o = shell("GEAR_NeckGaiter", nk.z - 0.01, hmin.z + 0.03, 0.01, 0.01, "olive", segs=24, rings=5, cy=nk.y, bvh=HEADBVH)
    finish(o, "olive", transfer="proxy")

# --------------------------------------------------------------- 8. fusion, nettoyage, poids
objs = [proxy, suit, shoes, eyes] + GEAR
for o in objs:
    for m in list(o.modifiers): o.modifiers.remove(m)
    o.parent = None
    while len(o.data.uv_layers) > 1: o.data.uv_layers.remove(o.data.uv_layers[-1])
    if o.data.uv_layers: o.data.uv_layers[0].name = "UVMap"
select_only(objs, proxy); bpy.ops.object.join()
chr_obj = bpy.context.active_object
chr_obj.name = f"CHR_{NAME}"; chr_obj.data.name = f"CHR_{NAME}_Mesh"
for g in list(chr_obj.vertex_groups):
    if g.name not in qbones: chr_obj.vertex_groups.remove(g)
tri_m = chr_obj.modifiers.new("Tri", "TRIANGULATE"); tri_m.min_vertices = 5; tri_m.keep_custom_normals = True
select_only([chr_obj]); bpy.ops.object.modifier_apply(modifier=tri_m.name)
bpy.ops.object.vertex_group_clean(group_select_mode="ALL", limit=0.01)
bpy.ops.object.vertex_group_limit_total(group_select_mode="ALL", limit=4)
bpy.ops.object.vertex_group_normalize_all(group_select_mode="ALL", lock_active=False)
unweighted = sum(1 for v in chr_obj.data.vertices if not v.groups)
REPORT["unweighted_verts"] = unweighted
chr_obj.parent = arm
mod = chr_obj.modifiers.new("Armature", "ARMATURE"); mod.object = arm

# --- AO cuite (Cycles) dans une couche de couleur « AO » (lue par le shader du jeu)
sc = bpy.context.scene
sc.render.engine = "CYCLES"; sc.cycles.samples = 64; sc.cycles.device = "CPU"
if sc.world is None: sc.world = bpy.data.worlds.new("BakeWorld")
sc.world.light_settings.distance = 0.18
for ca in list(chr_obj.data.color_attributes): chr_obj.data.color_attributes.remove(ca)
ao = chr_obj.data.color_attributes.new("AO", "BYTE_COLOR", "POINT"); chr_obj.data.color_attributes.active_color = ao
hidden = [o for o in bpy.data.objects if o.type == "MESH" and o is not chr_obj]
for o in hidden: o.hide_render = True
select_only([chr_obj]); bpy.ops.object.bake(type="AO", target="VERTEX_COLORS")
for o in hidden: o.hide_render = False
vals = [d.color[0] for d in ao.data]
REPORT["ao"] = {"min": round(min(vals), 3), "mean": round(sum(vals) / len(vals), 3)}
REPORT["tris"] = tri_count(chr_obj)
REPORT["materials"] = [m.name for m in chr_obj.data.materials]
log("tris", REPORT["tris"], "unweighted", unweighted)

# --------------------------------------------------------------- 9. sauvegarde (build_anims.py refait les anims d'arme et l'export FBX)
for a in bpy.data.actions: a.use_fake_user = True
idle = bpy.data.actions.get("Idle_Loop")
if idle:
    ad.action = idle
    if hasattr(ad, "action_slot") and idle.slots: ad.action_slot = idle.slots[0]
sc.frame_set(1)
for im in list(bpy.data.images):
    if im.users == 0: bpy.data.images.remove(im)
for mt in list(bpy.data.materials):
    if mt.users == 0: bpy.data.materials.remove(mt)
bpy.ops.file.pack_all()
bpy.ops.wm.save_as_mainfile(filepath=src_blend, compress=True)
json.dump(REPORT, open(os.path.join(CH, f"{TEAM}_real_report.json"), "w"), indent=1)
log("REPORT", json.dumps(REPORT))
