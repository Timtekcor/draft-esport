# Writes every image used by the CHR_ mesh as a PNG named like the FBX reference (basename of the image path),
# into the given folder, so Unity's material import finds them next to the FBX.
# blender -b --factory-startup --python export_char_textures.py -- <team> <outdir>
import bpy, os, sys
args = sys.argv[sys.argv.index("--") + 1:]
TEAM, OUTD = args[0], args[1]
bpy.ops.wm.open_mainfile(filepath=os.path.join(r"C:\Users\timot\Desktop\Timclaude\clutchdeck-assets\characters", TEAM + ".blend"))
chr_obj = [o for o in bpy.data.objects if o.name.startswith("CHR_")][0]
done = set()
for m in chr_obj.data.materials:
    for n in m.node_tree.nodes:
        if n.type != "TEX_IMAGE" or not n.image or n.image in done: continue
        im = n.image; done.add(im)
        base = os.path.basename(bpy.path.abspath(im.filepath)) or (im.name + ".png")
        stem = os.path.splitext(base)[0]
        out = os.path.join(OUTD, stem + ".png")
        im2 = im.copy(); im2.filepath_raw = out; im2.file_format = "PNG"; im2.save()
        print("[CD] tex", m.name, base, "->", out, im.size[:])
