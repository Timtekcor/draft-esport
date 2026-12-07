# Installs the MPFB2 extension (zip from extensions.blender.org) into the user extension repo and enables it.
# blender -b --python install_mpfb.py -- <zip>
import sys, bpy, addon_utils
zp = sys.argv[sys.argv.index("--") + 1]
repos = [r.module for r in bpy.context.preferences.extensions.repos]
print("repos", repos)
repo = "user_default" if "user_default" in repos else repos[-1]
bpy.ops.extensions.package_install_files(filepath=zp, repo=repo, enable_on_install=True)
bpy.ops.wm.save_userpref()
mods = [m.__name__ for m in addon_utils.modules() if "mpfb" in m.__name__]
print("MPFB modules:", mods)
