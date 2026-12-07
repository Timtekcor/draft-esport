"""Rendus QA du personnage réaliste : face, profil, dos, 3/4, gros plan, + poses (idle, course, accroupi, tir fusil, mort).
blender -b --factory-startup --python render_qa_real.py -- corsaires"""
import bpy, os, sys, math
from mathutils import Vector
TEAM = sys.argv[sys.argv.index("--") + 1]
CH = r"C:\Users\timot\Desktop\Timclaude\clutchdeck-assets\characters"
OUT = os.path.join(CH, "renders_real"); os.makedirs(OUT, exist_ok=True)
bpy.ops.wm.open_mainfile(filepath=os.path.join(CH, f"{TEAM}.blend"))
sc = bpy.context.scene
arm = bpy.data.objects["Armature"]; chr_obj = [o for o in bpy.data.objects if o.name.startswith("CHR_")][0]
for o in bpy.data.objects:
    if o.type in ("MESH", "EMPTY") and o is not chr_obj: o.hide_render = True
for m in chr_obj.data.materials:   # AO multipliée pour la présentation
    nt = m.node_tree; bsdf = nt.nodes.get("Principled BSDF"); s = bsdf.inputs["Base Color"]
    if s.links and s.links[0].from_node.type == "TEX_IMAGE":
        src = s.links[0].from_socket; attr = nt.nodes.new("ShaderNodeVertexColor"); attr.layer_name = "AO"
        mix = nt.nodes.new("ShaderNodeMix"); mix.data_type = "RGBA"; mix.blend_type = "MULTIPLY"; mix.inputs[0].default_value = 0.6
        nt.links.new(src, [i for i in mix.inputs if i.identifier == "A_Color"][0]); nt.links.new(attr.outputs["Color"], [i for i in mix.inputs if i.identifier == "B_Color"][0])
        nt.links.new([o for o in mix.outputs if o.identifier == "Result_Color"][0], s)
sc.render.engine = "BLENDER_EEVEE"; sc.view_settings.view_transform = "AgX"
for a_, v_ in (("use_raytracing", True), ("taa_render_samples", 48), ("use_shadows", True)):
    if hasattr(sc.eevee, a_): setattr(sc.eevee, a_, v_)
sc.render.resolution_x = sc.render.resolution_y = 900; sc.render.film_transparent = False
w = bpy.data.worlds.new("W"); w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (0.32, 0.33, 0.35, 1); w.node_tree.nodes["Background"].inputs[1].default_value = 0.6
sc.world = w
bpy.ops.mesh.primitive_plane_add(size=20); fl = bpy.context.active_object
mf = bpy.data.materials.new("F"); mf.use_nodes = True; mf.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.2, 0.2, 0.21, 1); fl.data.materials.append(mf)
def light(name, loc, e, size):
    d = bpy.data.lights.new(name, "AREA"); d.energy = e; d.size = size; o = bpy.data.objects.new(name, d); sc.collection.objects.link(o)
    o.location = loc; o.rotation_euler = (Vector((0, 0, 1)) - Vector(loc)).to_track_quat("-Z", "Y").to_euler() if False else (Vector((0, 0, 1.0)) - Vector(loc)).to_track_quat("-Z", "Y").to_euler()
light("Key", (-2.2, -2.6, 3.0), 900, 2.0); light("Fill", (2.6, -1.8, 1.6), 300, 3.0); light("Rim", (0.5, 2.8, 2.6), 700, 1.5)
cam_d = bpy.data.cameras.new("Cam"); cam_d.lens = 70; cam = bpy.data.objects.new("Cam", cam_d); sc.collection.objects.link(cam); sc.camera = cam
ad = arm.animation_data
def pose(action, t):
    a = bpy.data.actions.get(action)
    if a is None: return
    ad.action = a
    if hasattr(ad, "action_slot") and a.slots: ad.action_slot = a.slots[0]
    f0, f1 = a.frame_range; sc.frame_set(int(f0 + (f1 - f0) * t))
def shoot(name, az, dist=4.6, zt=0.95, zc=1.1, lens=70):
    cam_d.lens = lens; a = math.radians(az)
    cam.location = (math.sin(a) * dist, -math.cos(a) * dist, zc)
    cam.rotation_euler = (Vector((0, 0, zt)) - cam.location).to_track_quat("-Z", "Y").to_euler()
    sc.render.filepath = os.path.join(OUT, f"{TEAM}_{name}.png"); bpy.ops.render.render(write_still=True)
pose("Idle_Loop", 0.0)
shoot("face", 0); shoot("troisquarts", 35); shoot("profil", 90); shoot("dos", 180)
shoot("gros_plan", 20, dist=1.4, zt=1.6, zc=1.65, lens=60)
for act, t, nm in (("Sprint_Loop", 0.25, "pose_course"), ("Crouch_Idle_Loop", 0.0, "pose_accroupi"), ("Rifle_Idle_Aim", 0.0, "pose_fusil"), ("Death01", 0.95, "pose_mort")):
    pose(act, t); shoot(nm, 30)
print("[CD] renders in", OUT)
