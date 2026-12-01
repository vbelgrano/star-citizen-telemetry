"""Convierte GLB (glTF, con o sin Draco) a .holo SCH2 v2. Se ejecuta con Blender:
blender --background --factory-startup --python glb2holo.py -- <carpeta glb> <carpeta salida> [slug ...]
"""
import math, os, struct, sys
import bpy, bmesh
from mathutils import Matrix

args = sys.argv[sys.argv.index("--") + 1:]
SRC, DEST, only = args[0], args[1], set(args[2:])
TARGET_TRIANGLES, LEVEL1, LEVEL2 = 38000, 5000, 14000


def convert(path, out):
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.gltf(filepath=path)
    bm = bmesh.new()
    deps = bpy.context.evaluated_depsgraph_get()
    for obj in bpy.context.scene.objects:
        if obj.type != "MESH":
            continue
        mesh = bpy.data.meshes.new_from_object(obj.evaluated_get(deps))
        mesh.transform(obj.matrix_world)
        bm.from_mesh(mesh)
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    if not bm.faces:
        raise ValueError("sin geometría")
    size = max(max(v.co[i] for v in bm.verts) - min(v.co[i] for v in bm.verts) for i in range(3))
    bmesh.ops.remove_doubles(bm, verts=bm.verts[:], dist=size * 0.0008)

    merged = bpy.data.meshes.new("m")
    bm.to_mesh(merged)
    bm.free()
    obj = bpy.data.objects.new("m", merged)
    bpy.context.scene.collection.objects.link(obj)
    tris = len(merged.polygons)
    if tris > TARGET_TRIANGLES:
        mod = obj.modifiers.new("d", "DECIMATE")
        mod.ratio = TARGET_TRIANGLES / tris
    mesh = bpy.data.meshes.new_from_object(obj.evaluated_get(bpy.context.evaluated_depsgraph_get()))

    bm = bmesh.new()
    bm.from_mesh(mesh)
    bmesh.ops.triangulate(bm, faces=bm.faces[:])
    bm.normal_update()
    bm.verts.index_update()
    # Blender (z arriba) -> ejes de nave: x proa, y babor, z arriba
    verts = [(v.co.y, -v.co.x, v.co.z) for v in bm.verts]
    faces = [[v.index for v in f.verts] for f in bm.faces]
    creases = []
    for e in bm.edges:
        n = len(e.link_faces)
        if n == 0:
            continue
        if n != 2 or e.calc_face_angle(0.0) >= math.radians(30):
            creases.append((e.calc_length(), e.verts[0].index, e.verts[1].index))
    bm.free()
    creases.sort(reverse=True)  # las aristas largas dibujan la silueta: van en los primeros niveles

    lo = [min(v[i] for v in verts) for i in range(3)]
    hi = [max(v[i] for v in verts) for i in range(3)]
    index = "H" if len(verts) < 65536 else "I"
    flat = [i for f in faces for i in f]
    edges = [i for _, a, b in creases for i in (a, b)]
    data = bytearray(b"SCH2")
    data += struct.pack("<HHIIIIIIf6f", 2, 60, 0, len(verts), len(faces), len(creases),
                        min(LEVEL1, len(creases)), min(LEVEL2, len(creases)), hi[0] - lo[0], *lo, *hi)
    data += struct.pack(f"<{len(verts) * 3}f", *[c for v in verts for c in v])
    data += struct.pack(f"<{len(flat)}{index}", *flat)
    data += struct.pack(f"<{len(edges)}{index}", *edges)
    with open(out, "wb") as f:
        f.write(data)
    return len(verts), len(faces), len(creases)


os.makedirs(DEST, exist_ok=True)
ok = failed = skipped = 0
for name in sorted(os.listdir(SRC)):
    slug, ext = os.path.splitext(name)
    if ext != ".glb" or (only and slug not in only):
        continue
    out = os.path.join(DEST, slug + ".holo")
    if os.path.exists(out):
        skipped += 1
        continue
    try:
        print("OK", slug, *convert(os.path.join(SRC, name), out), flush=True)
        ok += 1
    except Exception as e:
        print("FALLO", slug, e, flush=True)
        failed += 1
print(f"RESUMEN convertidos {ok}, fallos {failed}, ya estaban {skipped}", flush=True)
