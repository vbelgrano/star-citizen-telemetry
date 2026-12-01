"""Complemento de Blender para abrir y guardar hologramas .holo (SCH2 v2).

Instalar: Edit > Preferences > Add-ons > (menú ▾) Install from Disk > este fichero, y activarlo.
Usar: File > Import / Export > SC holograma (.holo).

Las líneas del holograma se guardan en el atributo de arista "holo_line". Al exportar con "Conservar" salen esas y las
marcadas como Sharp (Edge > Mark Sharp); con "Recalcular" salen los bordes y las aristas de 30 grados o más.
"""
bl_info = {
    "name": "SC holograma (.holo)",
    "author": "SC Telemetry",
    "version": (1, 0, 0),
    "blender": (4, 2, 0),
    "location": "File > Import / Export",
    "category": "Import-Export",
}

import math
import os
import struct

import bmesh
import bpy
from bpy_extras.io_utils import ExportHelper, ImportHelper

HEADER = 60
MAX_BYTES = 32 * 1024 * 1024  # el mismo límite que la app
LINE = "holo_line"            # 0 = sin línea; n = línea número n (las primeras se ven con menos detalle)
LEVEL1, LEVEL2 = 5000, 14000  # para mallas que no venían de un .holo


def read_holo(path):
    if os.path.getsize(path) > MAX_BYTES:
        raise ValueError("fichero demasiado grande")
    with open(path, "rb") as f:
        data = f.read()
    if len(data) < HEADER or data[:4] != b"SCH2":
        raise ValueError("no es un .holo")
    version, header, _, nv, nt, ne, l1, l2 = struct.unpack_from("<HHIIIIII", data, 4)
    size = 2 if nv < 65536 else 4
    if version != 2 or header != HEADER or nv == 0 or HEADER + 12 * nv + size * (3 * nt + 2 * ne) != len(data):
        raise ValueError("versión o longitud no válida")
    coords = struct.unpack_from(f"<{nv * 3}f", data, HEADER)
    code = "H" if size == 2 else "I"
    offset = HEADER + 12 * nv
    tris = struct.unpack_from(f"<{nt * 3}{code}", data, offset)
    lines = struct.unpack_from(f"<{ne * 2}{code}", data, offset + size * nt * 3)
    if not all(math.isfinite(c) for c in coords) or max(tris + lines, default=0) >= nv:
        raise ValueError("datos no válidos")
    verts = [coords[i:i + 3] for i in range(0, len(coords), 3)]
    return (verts, [tris[i:i + 3] for i in range(0, len(tris), 3)],
            [lines[i:i + 2] for i in range(0, len(lines), 2)], l1, l2)


def import_holo(context, path):
    verts, tris, lines, l1, l2 = read_holo(path)
    name = os.path.splitext(os.path.basename(path))[0]
    mesh = bpy.data.meshes.new(name)
    # fichero: x proa, y babor, z arriba. En Blender la proa queda hacia +Y.
    mesh.from_pydata([(-y, x, z) for x, y, z in verts], [e for e in lines if e[0] != e[1]],
                     [t for t in tris if len(set(t)) == 3])
    mesh.update()
    rank = {}
    for i, (a, b) in enumerate(lines):
        rank.setdefault((min(a, b), max(a, b)), i + 1)
    values = [rank.get(tuple(sorted(e.vertices)), 0) for e in mesh.edges]
    mesh.attributes.new(LINE, "INT", "EDGE").data.foreach_set("value", values)

    obj = bpy.data.objects.new(name, mesh)
    obj["holo_level1"], obj["holo_level2"] = l1, l2
    context.collection.objects.link(obj)
    for other in context.selected_objects:
        other.select_set(False)
    obj.select_set(True)
    context.view_layer.objects.active = obj
    return obj


def export_holo(context, path, mode="KEEP"):
    objects = [o for o in context.selected_objects if o.type == "MESH"]
    objects = objects or [o for o in context.scene.objects if o.type == "MESH" and o.visible_get()]
    if not objects:
        raise ValueError("no hay ninguna malla que exportar")
    for o in objects:
        if o.mode == "EDIT":
            o.update_from_editmode()
    level1 = next((o["holo_level1"] for o in objects if "holo_level1" in o), LEVEL1)
    level2 = next((o["holo_level2"] for o in objects if "holo_level2" in o), LEVEL2)

    deps = context.evaluated_depsgraph_get()
    verts, tris, kept, added, creases = [], [], [], [], []
    for obj in objects:
        mesh = bpy.data.meshes.new_from_object(obj.evaluated_get(deps), preserve_all_data_layers=True, depsgraph=deps)
        mesh.transform(obj.matrix_world)
        if obj.matrix_world.determinant() < 0:
            mesh.flip_normals()
        base = len(verts)
        verts += [(v.co.y, -v.co.x, v.co.z) for v in mesh.vertices]  # de Blender a ejes de nave

        attribute = mesh.attributes.get(LINE)
        ranks = [d.value for d in attribute.data] if attribute and attribute.domain == "EDGE" else [0] * len(mesh.edges)
        for edge, number in zip(mesh.edges, ranks):
            a, b = (base + i for i in edge.vertices)
            if number > 0:
                kept.append((number, a, b))
            elif edge.use_edge_sharp:
                added.append((a, b))

        bm = bmesh.new()
        bm.from_mesh(mesh)
        bm.normal_update()
        bm.verts.index_update()
        for e in bm.edges:
            n = len(e.link_faces)
            if n and (n != 2 or e.calc_face_angle(0.0) >= math.radians(30)):
                creases.append((e.calc_length(), base + e.verts[0].index, base + e.verts[1].index))
        bmesh.ops.triangulate(bm, faces=bm.faces[:])
        bm.verts.index_update()
        tris += [[base + v.index for v in f.verts] for f in bm.faces]
        bm.free()
        bpy.data.meshes.remove(mesh)

    if mode == "KEEP" and (kept or added):
        kept.sort()
        # las añadidas van delante: si no, quedarían fuera de los niveles que dibuja la app
        lines = added + [(a, b) for _, a, b in kept]
        level1 = len(added) + sum(1 for n, _, _ in kept if n <= level1)
        level2 = len(added) + sum(1 for n, _, _ in kept if n <= level2)
    else:
        creases.sort(reverse=True)
        lines = [(a, b) for _, a, b in creases]
    level2 = min(level2, len(lines))
    level1 = min(level1, level2)

    if not verts:
        raise ValueError("la malla no tiene puntos")
    lo = [min(v[i] for v in verts) for i in range(3)]
    hi = [max(v[i] for v in verts) for i in range(3)]
    code = "H" if len(verts) < 65536 else "I"
    data = bytearray(b"SCH2")
    data += struct.pack("<HHIIIIIIf6f", 2, HEADER, 0, len(verts), len(tris), len(lines), level1, level2,
                        hi[0] - lo[0], *lo, *hi)
    data += struct.pack(f"<{len(verts) * 3}f", *[c for v in verts for c in v])
    data += struct.pack(f"<{len(tris) * 3}{code}", *[i for t in tris for i in t])
    data += struct.pack(f"<{len(lines) * 2}{code}", *[i for e in lines for i in e])
    if len(data) > MAX_BYTES:
        raise ValueError("el resultado supera los 32 MB: simplifica la malla (modificador Decimate)")
    with open(path, "wb") as f:
        f.write(data)
    return len(verts), len(tris), len(lines)


class ImportHolo(bpy.types.Operator, ImportHelper):
    """Abre un holograma .holo como malla"""
    bl_idname = "import_scene.sc_holo"
    bl_label = "Importar .holo"
    bl_options = {"UNDO"}
    filename_ext = ".holo"
    filter_glob: bpy.props.StringProperty(default="*.holo", options={"HIDDEN"})

    def execute(self, context):
        try:
            import_holo(context, self.filepath)
        except (OSError, ValueError, struct.error) as e:
            self.report({"ERROR"}, str(e))
            return {"CANCELLED"}
        return {"FINISHED"}


class ExportHolo(bpy.types.Operator, ExportHelper):
    """Guarda las mallas seleccionadas (o todas las visibles) como .holo"""
    bl_idname = "export_scene.sc_holo"
    bl_label = "Exportar .holo"
    filename_ext = ".holo"
    filter_glob: bpy.props.StringProperty(default="*.holo", options={"HIDDEN"})
    lines: bpy.props.EnumProperty(name="Líneas", default="KEEP", items=[
        ("KEEP", "Conservar", "Las originales más las aristas marcadas como Sharp"),
        ("AUTO", "Recalcular", "Bordes y aristas de 30 grados o más")])

    def execute(self, context):
        try:
            v, t, e = export_holo(context, self.filepath, self.lines)
        except (OSError, ValueError, struct.error) as e_:
            self.report({"ERROR"}, str(e_))
            return {"CANCELLED"}
        self.report({"INFO"}, f"{v} puntos, {t} triángulos, {e} líneas")
        return {"FINISHED"}


def _menu_import(self, context):
    self.layout.operator(ImportHolo.bl_idname, text="SC holograma (.holo)")


def _menu_export(self, context):
    self.layout.operator(ExportHolo.bl_idname, text="SC holograma (.holo)")


def register():
    bpy.utils.register_class(ImportHolo)
    bpy.utils.register_class(ExportHolo)
    bpy.types.TOPBAR_MT_file_import.append(_menu_import)
    bpy.types.TOPBAR_MT_file_export.append(_menu_export)


def unregister():
    bpy.types.TOPBAR_MT_file_export.remove(_menu_export)
    bpy.types.TOPBAR_MT_file_import.remove(_menu_import)
    bpy.utils.unregister_class(ExportHolo)
    bpy.utils.unregister_class(ImportHolo)


if __name__ == "__main__":
    register()
