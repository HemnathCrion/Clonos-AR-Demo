"""Headless optimizer. Usage: blender -b ClonosFinel.blend --python Tools/optimize_clonos.py -- <outdir>. Never saves the .blend; copy the FBX, PNG and JSON from <outdir> to Assets/Clonos AR Demo/Models, then run Clonos > Build AR Scene."""
import bpy, sys, os, re, json, math, time, collections
import numpy as np
from mathutils import Vector

OUT = sys.argv[sys.argv.index('--') + 1]
os.makedirs(OUT, exist_ok=True)
T0 = time.time()
def log(*a): print('[opt %6.1fs]' % (time.time() - T0), *a, flush=True)

TANKS = ['T01_O', 'T01_O_1', 'T01_O_003', 'T09_O_015', 'T09_O_019', 'T06_O', 'T07_O', 'T08_O', 'T20_O',
         'T09_O', 'T10_O', 'T24_O', 'T25shell_O', 'T26shell_O', 'Fire_Water_Tank_1', 'Fire_Water_Tank_2',
         'Fire_Water_Tank_3', 'Fire_Water_Tank_4', 'SPH_RSR', 'Full_Tank_12', 'Full_Tank_13']
EQUIPMENT = {
    'Pump': ['EthanolPumpSmall_O', 'EthanolPump1_O', 'EthanolPump2_O', 'Engine_05_1', 'Engine_05_2',
             'Engine_05_3', 'Engine_05_4', 'Engine_05_5', 'Motor_01_1'],
    'Building': ['Calibration_Tower_Shed', 'Air_Compressor_Shed_O', 'Plant'],
    'Electrical': ['New_PMCC_Panel', 'New_MLDB_Panel', 'PDB__Power_Distribution_Board_'],
    'Vessel': ['CapacityFuelTank_FWPH', 'CapacityFuelTank_FWPH_1', 'CapacityFuelTank_FWPH_2',
               'CapacityFuelTank_FWPH_3', 'CapacityFuelTank_FWPH_4', 'Z_03_FoamTank', 'Z_03_FoamTank_09_10'],
}
# per LOD: (total triangle budget, smallest kept object in metres, cylinder side scale)
LODS = [(420000, 0.6, 1.0), (170000, 1.5, 0.7), (60000, 4.0, 0.45)]
CELL = 130.0

objs = [o for o in bpy.context.scene.objects if o.type == 'MESH']
def bounds(o):
    w = np.array([o.matrix_world @ Vector(c) for c in o.bound_box])
    return w.min(0), w.max(0)
BB = {o.name: bounds(o) for o in objs}
def tris(me): return sum(len(p.vertices) - 2 for p in me.polygons)
TRI = {}
for o in objs:
    if o.data.name not in TRI: TRI[o.data.name] = tris(o.data)

stats = {'source': {'objects': len(bpy.context.scene.objects), 'meshes': len(objs),
                    'triangles': sum(TRI[o.data.name] for o in objs),
                    'vertices': sum(len(o.data.vertices) for o in objs),
                    'materials': len(bpy.data.materials)}}

# ---- strays and exact duplicates
centers = np.array([(BB[o.name][0] + BB[o.name][1]) / 2 for o in objs])
lo, hi = np.percentile(centers, 0.5, axis=0), np.percentile(centers, 99.5, axis=0)
margin = np.array([250.0, 250.0, 80.0])
strays = [o.name for o, c in zip(objs, centers) if (c < lo - margin).any() or (c > hi + margin).any()]
seen, dups = set(), []
for o in objs:
    a, b = BB[o.name]
    k = (TRI[o.data.name], len(o.data.vertices), tuple(np.round(a, 2)), tuple(np.round(b, 2)))
    if k in seen: dups.append(o.name)
    else: seen.add(k)
drop = set(strays) | set(dups)
objs = [o for o in objs if o.name not in drop]
stats['removed'] = {'strays': strays, 'duplicate_objects': len(dups)}
log('strays', strays, 'dups', len(dups))

# ---- interactive assets
by_name = {o.name: o for o in objs}
assets, owner = {}, {}
for n in TANKS:
    if n in by_name:
        assets[n] = {'type': 'Tank', 'parts': [n]}; owner[n] = n
for typ, names in EQUIPMENT.items():
    for n in names:
        if n in by_name:
            assets[n] = {'type': typ, 'parts': [n]}; owner[n] = n
# coaxial roofs / rings / curved stairs belong to their tank
for n, a in list(assets.items()):
    if a['type'] != 'Tank' or n.startswith(('Full_', 'SPH')): continue
    s0, s1 = BB[n]; sc = (s0 + s1) / 2; dia = min(s1[0] - s0[0], s1[1] - s0[1])
    for o in objs:
        if o.name in owner: continue
        a0, a1 = BB[o.name]; c = (a0 + a1) / 2; d = a1 - a0
        if np.hypot(*(c - sc)[:2]) < max(2.0, dia * 0.08) and dia * 0.6 <= max(d[0], d[1]) <= dia * 1.35 and a0[2] >= s0[2] - 1:
            a['parts'].append(o.name); owner[o.name] = n
log('assets', len(assets), 'parts', len(owner))

# ---- palette from material base colours
def base_color(m):
    if m and m.node_tree:
        for nd in m.node_tree.nodes:
            if nd.type == 'BSDF_PRINCIPLED':
                return tuple(nd.inputs['Base Color'].default_value)[:3]
    return tuple(m.diffuse_color)[:3] if m else (0.7, 0.7, 0.7)
def srgb(c): return 12.92 * c if c <= 0.0031308 else 1.055 * c ** (1 / 2.4) - 0.055
palette, matcell = [], {}
for m in list(bpy.data.materials) + [None]:
    c = tuple(round(srgb(max(0, min(1, v))) * 32) / 32 for v in base_color(m))
    if c not in palette: palette.append(c)
    matcell[m.name if m else None] = palette.index(c)
N = max(1, math.ceil(math.sqrt(len(palette))))
S = 8
img = np.ones((N * S, N * S, 4), dtype=np.float32)
for i, c in enumerate(palette):
    y, x = divmod(i, N); img[y * S:(y + 1) * S, x * S:(x + 1) * S, :3] = c
bi = bpy.data.images.new('ClonosPalette', N * S, N * S, alpha=True)
bi.pixels.foreach_set(img.ravel()); bi.filepath_raw = os.path.join(OUT, 'ClonosPalette.png'); bi.file_format = 'PNG'; bi.save()
log('palette colours', len(palette))

# ---- simple cylinder detection (rebuilt with fewer sides instead of collapsing)
def cylinder_info(me):
    nv = len(me.vertices)
    if nv < 16 or nv > 260 or len(me.polygons) > 400: return None
    co = np.empty(nv * 3, dtype=np.float32); me.vertices.foreach_get('co', co); co = co.reshape(-1, 3).astype(np.float64)
    for ax in range(3):
        h = co[:, ax]; h0, h1 = h.min(), h.max()
        if h1 - h0 <= 1e-6: continue
        tol = (h1 - h0) * 0.01
        if not np.all((h - h0 < tol) | (h1 - h < tol)): continue
        u, v = [i for i in range(3) if i != ax]
        cu, cv = (co[:, u].min() + co[:, u].max()) / 2, (co[:, v].min() + co[:, v].max()) / 2
        r = np.hypot(co[:, u] - cu, co[:, v] - cv); R = r.max()
        rim = r > R * 0.95
        if R <= 0 or not np.all(rim | (r < R * 0.05)): continue
        n = int(rim.sum()) // 2
        if n < 8: continue
        # a real cylinder has evenly spaced rim points; square frames also sit on a circle but do not
        ang = np.sort(np.unique(np.round(np.arctan2(co[rim, v] - cv, co[rim, u] - cu) % (2 * math.pi), 2) % 6.28))
        if len(ang) != n: continue
        gaps = np.diff(np.append(ang, ang[0] + 2 * math.pi))
        if gaps.max() > 1.4 * 2 * math.pi / n or gaps.min() < 0.6 * 2 * math.pi / n: continue
        caps = any(abs(p.normal[ax]) > 0.9 for p in me.polygons)
        mi = collections.Counter(p.material_index for p in me.polygons).most_common(1)[0][0]
        return (ax, u, v, cu, cv, h0, h1, R, n, caps, mi)
    return None

def make_cylinder(ci, sides):
    ax, u, v, cu, cv, h0, h1, R, n, caps, mi = ci
    verts = []
    for h in (h0, h1):
        for i in range(sides):
            a = 2 * math.pi * i / sides
            p = [0.0, 0.0, 0.0]; p[ax] = h; p[u] = cu + R * math.cos(a); p[v] = cv + R * math.sin(a)
            verts.append(p)
    faces = [[i, (i + 1) % sides, (i + 1) % sides + sides, i + sides] for i in range(sides)]
    if caps: faces += [list(range(sides))[::-1], list(range(sides, 2 * sides))]
    V = np.array(verts)
    # make every face point outwards whatever the axis handedness
    mid = V.mean(0)
    for f in faces:
        p = V[f]; nrm = np.cross(p[1] - p[0], p[2] - p[0])
        if np.dot(nrm, p.mean(0) - mid) < 0: f.reverse()
    return V, faces

CYL = {}
for o in objs:
    if o.name not in owner and o.data.name not in CYL: CYL[o.data.name] = cylinder_info(o.data)
log('cylinders', sum(1 for v in CYL.values() if v))

def _ground(o):
    a0, a1 = BB[o.name]; d = a1 - a0
    return max(d[0], d[1]) > 15 and (d[2] < 1.5 or (TRI[o.data.name] < 600 and d[2] < 6))
GROUND = {o.name for o in objs if _ground(o)}
GROUND_MESH = {o.data.name for o in objs if o.name in GROUND}
log('ground objects', len(GROUND))

# ---- clean unique meshes once: merge duplicate verts, planar dissolve
import bmesh
done = set(); removed_v = 0
for o in objs:
    me = o.data
    if me.name in done or CYL.get(me.name) or me.name in GROUND_MESH: continue
    done.add(me.name)
    if len(me.polygons) <= 12: continue
    bm = bmesh.new(); bm.from_mesh(me)
    before = len(bm.verts)
    size = max(o.dimensions) or 1
    sc = max(abs(s) for s in o.matrix_world.to_scale()) or 1
    bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=min(0.01, size * 0.002) / sc)
    removed_v += before - len(bm.verts)
    bmesh.ops.dissolve_limit(bm, angle_limit=math.radians(2.0), verts=bm.verts, edges=bm.edges, delimit={'MATERIAL'})
    bmesh.ops.triangulate(bm, faces=bm.faces)
    bm.to_mesh(me); bm.free()
for k in list(TRI): pass
TRI = {}
for o in objs:
    if o.data.name not in TRI: TRI[o.data.name] = tris(o.data)
log('cleaned; merged verts', removed_v, 'tris now', sum(TRI[o.data.name] for o in objs))
stats['removed']['duplicate_vertices'] = removed_v
stats['after_cleanup_triangles'] = sum(TRI[o.data.name] for o in objs)

for o in objs:
    for m in list(o.modifiers): o.modifiers.remove(m)

# ---- island simplification: collapse decimation stalls on meshes made of many loose parts
ROD = [0.35, 0.8, 1.8]; BOX = [0.9, 2.0, 5.0]; DROP = [0.25, 0.7, 2.0]
def islands_of(me):
    nv = len(me.vertices)
    ed = np.empty(len(me.edges) * 2, dtype=np.int32); me.edges.foreach_get('vertices', ed); ed = ed.reshape(-1, 2)
    lab = np.arange(nv)
    while len(ed):
        m = np.minimum(lab[ed[:, 0]], lab[ed[:, 1]])
        new = lab.copy(); np.minimum.at(new, ed[:, 0], m); np.minimum.at(new, ed[:, 1], m)
        new = new[new]
        if np.array_equal(new, lab): break
        lab = new
    return lab

BOXF = [[0,1,3,2],[4,6,7,5],[0,4,5,1],[2,3,7,6],[0,2,6,4],[1,5,7,3]]
def simplify_islands(me, scale, lod, factor):
    nv = len(me.vertices)
    co = np.empty(nv * 3, dtype=np.float32); me.vertices.foreach_get('co', co); co = co.reshape(-1, 3).astype(np.float64)
    lab = islands_of(me)
    faces = collections.defaultdict(list)
    for p in me.polygons:
        vs = list(p.vertices); faces[int(lab[vs[0]])].append((vs, p.material_index))
    order = np.argsort(lab, kind='stable'); keys, start = np.unique(lab[order], return_index=True)
    V, F, M = [], [], []
    largest = None
    def emit(verts, fs, mi):
        base = len(V); V.extend(verts)
        for f in fs: F.append([base + i for i in f]); M.append(mi)
    for k, ids in zip(keys, np.split(order, start[1:])):
        fl = faces.get(int(k))
        if not fl: continue
        P = co[ids]; c = P.mean(0)
        _, vec = np.linalg.eigh(np.cov((P - c).T) if len(P) > 1 else np.eye(3))
        vec = vec[:, ::-1]
        if np.linalg.det(vec) < 0: vec[:, 2] = -vec[:, 2]
        Q = (P - c) @ vec; q0, q1 = Q.min(0), Q.max(0)
        ext = (q1 - q0) * scale
        big, mid = ext.max(), np.sort(ext)[1]
        mi = fl[0][1]
        ntri = sum(len(f) - 2 for f, _ in fl)
        if largest is None or big > largest[0]: largest = (big, c, vec, q0, q1, mi)
        if big < DROP[lod] * factor: continue
        corners = [[q0[0] if i & 4 == 0 else q1[0], q0[1] if i & 2 == 0 else q1[1], q0[2] if i & 1 == 0 else q1[2]] for i in range(8)]
        axis = int(np.argmax(q1 - q0)); u, v = [i for i in range(3) if i != axis]
        if mid < ROD[lod] * factor and ntri > 12 and big > 3 * mid:
            sides = 4 if lod == 0 else 3
            cu, cv = (q0[u] + q1[u]) / 2, (q0[v] + q1[v]) / 2
            r = ((q1[u] - q0[u]) + (q1[v] - q0[v])) / 4
            ring = []
            for h in (q0[axis], q1[axis]):
                for i in range(sides):
                    a = 2 * math.pi * i / sides
                    p = [0.0, 0.0, 0.0]; p[axis] = h; p[u] = cu + r * math.cos(a); p[v] = cv + r * math.sin(a); ring.append(p)
            W = np.array(ring) @ vec.T + c
            fs = [[i, (i + 1) % sides, (i + 1) % sides + sides, i + sides] for i in range(sides)]
            mid_pt = W.mean(0)
            for f in fs:
                t = W[f]
                if np.dot(np.cross(t[1] - t[0], t[2] - t[0]), t.mean(0) - mid_pt) < 0: f.reverse()
            emit(W.tolist(), fs, mi)
        elif big < BOX[lod] * factor and ntri > 12:
            W = np.array(corners) @ vec.T + c
            mid_pt = W.mean(0); fs = [list(f) for f in BOXF]
            for f in fs:
                t = W[f]
                if np.dot(np.cross(t[1] - t[0], t[2] - t[0]), t.mean(0) - mid_pt) < 0: f.reverse()
            emit(W.tolist(), fs, mi)
        else:
            local = {int(g): i for i, g in enumerate(ids)}
            emit(P.tolist(), [[local[g] for g in f] for f, _ in fl], mi)
            if len({m for _, m in fl}) > 1:
                M[-len(fl):] = [m for _, m in fl]
    if not F and largest:
        _, c, vec, q0, q1, mi = largest
        W = np.array([[q0[0] if i & 4 == 0 else q1[0], q0[1] if i & 2 == 0 else q1[1], q0[2] if i & 1 == 0 else q1[2]] for i in range(8)]) @ vec.T + c
        emit(W.tolist(), BOXF, mi)
    out = bpy.data.meshes.new(me.name + '_s%d' % lod)
    out.from_pydata(V, [], F)
    for m in me.materials: out.materials.append(m)
    out.polygons.foreach_set('material_index', np.array(M, dtype=np.int32))
    out.update()
    return out

def build(lod):
    budget, minsize, sidescale = LODS[lod]
    keep, cyl, cylsides = [], [], {}
    diag = {}
    for o in objs:
        a0, a1 = BB[o.name]; d = a1 - a0
        if o.name not in owner and d.max() < minsize: continue
        diag[o.name] = float(np.linalg.norm(d))
        ci = CYL.get(o.data.name) if o.name not in owner else None
        if ci:
            ax = ci[0]; sc = o.matrix_world.to_scale()
            r = ci[7] * max(abs(sc[ci[1]]), abs(sc[ci[2]]))
            s = 5 if r < 0.2 else 6 if r < 0.5 else 10 if r < 1.2 else 16 if r < 4 else 36
            cylsides[o.name] = max(3 if lod == 2 else 4 if lod == 1 else 5, min(ci[8], int(round(s * sidescale))))
            cyl.append(o)
        else: keep.append(o)
    original, cache, T = {}, {}, {}
    for o in keep:
        n = TRI[o.data.name]; T[o.name] = n
        if n <= 24 or o.name in TANKS or o.name in GROUND: continue
        sc = max(abs(x) for x in o.matrix_world.to_scale()) or 1
        key = (o.data.name, o.name in owner)
        if key not in cache: cache[key] = simplify_islands(o.data, sc, lod, 0.5 if o.name in owner else 1.0)
        original[o.name] = o.data
        slots = [(sl.link, sl.material) for sl in o.material_slots]
        o.data = cache[key]
        for sl, (link, m) in zip(o.material_slots, slots):
            sl.link = link; sl.material = m
        T[o.name] = tris(o.data)
    log('lod', lod, 'after island simplification', sum(T.values()))
    cyl_tris = sum(cylsides[o.name] * (4 if CYL[o.data.name][9] else 2) for o in cyl)

    def target(o, k):
        n = T[o.name]
        if o.name in GROUND: return n
        boost = 3.0 if o.name in owner else 1.0
        floor = 12 if lod else 20
        if o.name in owner: floor = [600, 250, 100][lod]
        if o.name in TANKS: floor = [3000, 1200, 400][lod]
        return min(n, max(floor, k * boost * diag[o.name] ** 1.3))
    want = max(budget - cyl_tris, budget * 0.35)
    a, b = 1e-3, 1e4
    for _ in range(50):
        k = math.sqrt(a * b)
        if sum(target(o, k) for o in keep) > want: b = k
        else: a = k
    k = a
    for o in keep:
        n = T[o.name]; t = target(o, k)
        m = o.modifiers.get('d')
        if t < n * 0.97:
            if not m: m = o.modifiers.new('d', 'DECIMATE')
            m.ratio = t / n; m.use_collapse_triangulate = True; m.show_viewport = True
        elif m: o.modifiers.remove(m)
    dg = bpy.context.evaluated_depsgraph_get(); dg.update()

    groups = collections.defaultdict(lambda: {'v': [], 'f': [], 'c': [], 'n': 0})
    def add(key, V, faces, cells, M):
        g = groups[key]
        M = np.array(M)
        W = V @ M[:3, :3].T + M[:3, 3]
        flip = np.linalg.det(M[:3, :3]) < 0
        base = g['n']
        g['v'].append(W); g['n'] += len(W)
        for f, c in zip(faces, cells):
            g['f'].append([base + i for i in (reversed(f) if flip else f)]); g['c'].append(c)
    def key_of(o):
        if o.name in owner: return 'Asset_' + owner[o.name]
        a0, a1 = BB[o.name]; c = (a0 + a1) / 2
        return 'Chunk_%d_%d' % (math.floor(c[0] / CELL), math.floor(c[1] / CELL))
    def cell(o, mi):
        s = o.material_slots
        return matcell[s[mi].material.name if mi < len(s) and s[mi].material else None]
    for o in keep:
        ev = o.evaluated_get(dg); me = ev.to_mesh()
        nv = len(me.vertices)
        co = np.empty(nv * 3, dtype=np.float32); me.vertices.foreach_get('co', co)
        faces = [list(p.vertices) for p in me.polygons]
        cells = [cell(o, p.material_index) for p in me.polygons]
        ev.to_mesh_clear()
        if faces: add(key_of(o), co.reshape(-1, 3).astype(np.float64), faces, cells, o.matrix_world)
    for o in cyl:
        ci = CYL[o.data.name]
        V, faces = make_cylinder(ci, cylsides[o.name])
        add(key_of(o), V, faces, [cell(o, ci[10])] * len(faces), o.matrix_world)
    for o in keep:
        m = o.modifiers.get('d')
        if m: o.modifiers.remove(m)
        if o.name in original:
            slots = [(sl.link, sl.material) for sl in o.material_slots]
            o.data = original[o.name]
            for sl, (link, mm) in zip(o.material_slots, slots):
                sl.link = link; sl.material = mm
    for me in cache.values(): bpy.data.meshes.remove(me)
    log('lod', lod, 'kept', len(keep), 'cylinders', len(cyl), 'k', round(k, 3))
    return groups

all_groups = [build(i) for i in range(len(LODS))]

# pivot: footprint centre, lowest point on the ground
pts = np.concatenate([v for g in all_groups[0].values() for v in g['v']])
mn, mx = pts.min(0), pts.max(0)
pivot = np.array([(mn[0] + mx[0]) / 2, (mn[1] + mx[1]) / 2, mn[2]])
stats['size_m'] = (mx - mn).tolist()

mat = bpy.data.materials.new('ClonosPalette')
coll = bpy.data.collections.new('Optimized'); bpy.context.scene.collection.children.link(coll)
made, meta = [], {'assets': []}
lodstats = []
for lod, groups in enumerate(all_groups):
    nt = nv = 0
    for key, g in sorted(groups.items()):
        V = np.concatenate(g['v']) - pivot
        me = bpy.data.meshes.new(f'{key}_LOD{lod}')
        me.from_pydata(V.tolist(), [], g['f'])
        uv = me.uv_layers.new(name='UVMap')
        lt = np.array([len(f) for f in g['f']])
        cells = np.repeat(np.array(g['c']), lt)
        uvs = np.stack([(cells % N + 0.5) / N, (cells // N + 0.5) / N], axis=1).astype(np.float32)
        uv.data.foreach_set('uv', uvs.ravel())
        me.materials.append(mat)
        me.polygons.foreach_set('use_smooth', np.ones(len(me.polygons), dtype=bool))
        me.set_sharp_from_angle(angle=math.radians(40))
        ob = bpy.data.objects.new(f'{key}_LOD{lod}', me); coll.objects.link(ob); made.append(ob)
        nt += int((lt - 2).sum()); nv += len(V)
    lodstats.append({'triangles': nt, 'vertices': nv, 'meshes': len(groups)})
    log('lod', lod, lodstats[-1])
stats['lods'] = lodstats
for n, a in sorted(assets.items()):
    meta['assets'].append({'node': 'Asset_' + n, 'tag': n, 'type': a['type'], 'parts': len(a['parts'])})

bpy.ops.object.select_all(action='DESELECT')
for o in made: o.select_set(True)
bpy.context.view_layer.objects.active = made[0]
fbx = os.path.join(OUT, 'Clonos_Optimized.fbx')
bpy.ops.export_scene.fbx(filepath=fbx, use_selection=True, object_types={'MESH'}, apply_unit_scale=True,
                         apply_scale_options='FBX_SCALE_ALL', axis_forward='-Z', axis_up='Y',
                         bake_space_transform=True, mesh_smooth_type='OFF', add_leaf_bones=False,
                         bake_anim=False, path_mode='STRIP', use_mesh_modifiers=False, use_triangles=True)
stats['fbx_mb'] = os.path.getsize(fbx) / 1e6
json.dump(meta, open(os.path.join(OUT, 'clonos_assets.json'), 'w'), indent=1)
json.dump(stats, open(os.path.join(OUT, 'optimization_stats.json'), 'w'), indent=1)
log('DONE', json.dumps(stats))
