"""Exports T09_O and T10_O without decimation (it collapsed their roof walkways) to Models/clonos_tank_repair.json.
Run in Blender's Python console / Text editor with ClonosFinel.blend open. It only reads the scene.
Then run Clonos > Rebuild Model Prefab in Unity."""
import bpy, json, math
import numpy as np
from mathutils import Vector

# adjust if the project moves
OUT = r"D:\Crion_Works\Git Hub_Projects\Clonos_AR_Demo\Clonos AR Demo\Assets\Clonos AR Demo\Models\clonos_tank_repair.json"
REPAIR = ['T09_O', 'T10_O']
meta = json.load(open(OUT.replace('clonos_tank_repair', 'clonos_assets')))
src = {o.name: o for o in bpy.context.scene.objects if o.type == 'MESH'}

def bounds(o):
    w = np.array([o.matrix_world @ Vector(c) for c in o.bound_box])
    return w.min(0), w.max(0)

def base_color(m):
    if m and m.node_tree:
        for nd in m.node_tree.nodes:
            if nd.type == 'BSDF_PRINCIPLED':
                return tuple(nd.inputs['Base Color'].default_value)[:3]
    return tuple(m.diffuse_color)[:3] if m else (0.7, 0.7, 0.7)

def srgb(c): return 12.92 * c if c <= 0.0031308 else 1.055 * c ** (1 / 2.4) - 0.055

# same palette as optimize_clonos.py
palette, cell = [], {}
for m in list(bpy.data.materials) + [None]:
    c = tuple(round(srgb(max(0, min(1, v))) * 32) / 32 for v in base_color(m))
    if c not in palette: palette.append(c)
    cell[m.name if m else None] = palette.index(c)
N = max(1, math.ceil(math.sqrt(len(palette))))

refs = []
for a in meta['assets']:
    if a['parts'] == 1 and a['tag'] in src:
        lo, hi = bounds(src[a['tag']]); refs.append({'node': a['node'], 'c': ((lo + hi) / 2).tolist()})

tanks = []
for n in REPAIR:
    s0, s1 = bounds(src[n]); sc = (s0 + s1) / 2; dia = min(s1[0] - s0[0], s1[1] - s0[1]); parts = [src[n]]
    for o in src.values():
        if o.name in REPAIR: continue
        a0, a1 = bounds(o); c = (a0 + a1) / 2; d = a1 - a0
        if np.hypot(*(c - sc)[:2]) < max(2.0, dia * 0.08) and dia * 0.6 <= max(d[0], d[1]) <= dia * 1.35 and a0[2] >= s0[2] - 1:
            parts.append(o)
    V, NR, UV = [], [], []
    for o in parts:
        me = o.data; M = o.matrix_world; R = M.to_3x3(); NM = R.inverted().transposed(); flip = R.determinant() < 0
        W = [M @ v.co for v in me.vertices]; cn = me.corner_normals; slots = o.material_slots
        for t in me.loop_triangles:
            loops = list(t.loops)
            if flip: loops.reverse()
            i = t.material_index
            k = cell[slots[i].material.name if i < len(slots) and slots[i].material else None]
            for L in loops:
                p = W[me.loops[L].vertex_index]; q = (NM @ Vector(cn[L].vector)).normalized()
                V += [round(p.x, 4), round(p.y, 4), round(p.z, 4)]; NR += [round(q.x, 3), round(q.y, 3), round(q.z, 3)]
            UV += [(k % N + 0.5) / N, (k // N + 0.5) / N]
    tanks.append({'node': 'Asset_' + n, 'parts': [o.name for o in parts], 'v': V, 'n': NR, 'uv': UV})
json.dump({'refs': refs, 'tanks': tanks}, open(OUT, 'w'), separators=(',', ':'))
print('wrote', OUT)
