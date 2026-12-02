"""
EcoWash - restoration-bay machine generator (Blender 4.x / 5.x)

Builds the four machines the technician restores and exports each one as an FBX into
the Unity project:

    Assets/EcoWash/Models/Machines/<Name>.fbx

    Juggernaut  - heavy bipedal artillery walker        (rust job)
    Colossus    - six-legged siege walker               (mud job)
    Strider     - organic-legged recon walker           (vines job)
    Skitter     - small four-legged maintenance drone   (dirt job)

All designs are original. Every machine is one mesh with:
  * a "Col" colour attribute holding the paint scheme (Unity reads it as vertex colour)
  * a non-overlapping UV0 layout (Smart UV Project) used by the grime-mask painter

Detail is modelled, not textured: armour panels get recessed seam lines, and the kit
adds hydraulic pistons, bolts, vents, cables, lenses and muscle-bundle limbs.

Run headless from the EcoWash project folder:

    /Applications/Blender.app/Contents/MacOS/Blender --background --factory-startup \
        --python Tools/Blender/build_machines.py

A copy of the generated scene is saved to Tools/Blender/Source/machines.blend
(outside Assets/ on purpose: Unity would otherwise try to import the .blend itself).
"""

import math
import os
import random

import bmesh
import bpy
from mathutils import Matrix, Vector

HERE = os.path.dirname(os.path.abspath(__file__))
PROJECT = os.path.abspath(os.path.join(HERE, "..", ".."))
EXPORT_DIR = os.path.join(PROJECT, "Assets", "EcoWash", "Models", "Machines")
BLEND_OUT = os.path.join(HERE, "Source", "machines.blend")

V = Vector
RNG = random.Random(20261201)

# --------------------------------------------------------------------------
# Paint palette.  "camo*" entries are resolved per face into a blocky pattern.
# --------------------------------------------------------------------------
PALETTE = {
    "gunmetal": (0.30, 0.32, 0.34),
    "steel": (0.55, 0.57, 0.58),
    "dark": (0.11, 0.12, 0.13),
    "joint": (0.06, 0.06, 0.07),
    "red": (0.95, 0.08, 0.05),
    "amber": (1.00, 0.55, 0.08),
    "cyan": (0.10, 0.85, 0.95),
    "hazard": (0.92, 0.70, 0.10),
    "olive": (0.36, 0.38, 0.28),
    "sand": (0.66, 0.60, 0.44),
    "bronze": (0.50, 0.38, 0.24),
    "rubber": (0.17, 0.16, 0.16),
    "muscle": (0.24, 0.25, 0.26),
    "glass": (0.10, 0.22, 0.28),
    "white": (0.80, 0.80, 0.78),
    "orange": (0.85, 0.36, 0.08),
    "camo_grey": (0.0, 0.0, 0.0),   # resolved: urban grey blocks
    "camo_sand": (0.0, 0.0, 0.0),   # resolved: desert blocks
}
CAMO = {
    "camo_grey": [(0.42, 0.44, 0.44), (0.58, 0.60, 0.59), (0.30, 0.33, 0.33), (0.47, 0.50, 0.45)],
    "camo_sand": [(0.62, 0.57, 0.42), (0.52, 0.48, 0.34), (0.70, 0.66, 0.52), (0.44, 0.43, 0.33)],
}
KEYS = list(PALETTE.keys())


def pal(name):
    return KEYS.index(name)


def hash3(x, y, z, seed=0):
    h = (x * 73856093) ^ (y * 19349663) ^ (z * 83492791) ^ (seed * 2654435761)
    h &= 0xFFFFFFFF
    h = ((h ^ (h >> 13)) * 1274126177) & 0xFFFFFFFF
    h ^= h >> 16
    return (h & 0xFFFFFF) / float(0xFFFFFF)


def orient(direction, up_hint=V((0, 0, 1))):
    """Rotation matrix whose local Z points along 'direction' (local Y stays near up_hint)."""
    z = direction.normalized()
    x = up_hint.cross(z)
    if x.length < 1e-4:
        x = V((1, 0, 0)).cross(z)
    x.normalize()
    y = z.cross(x).normalized()
    return Matrix((x, y, z)).transposed().to_4x4()


def euler(rot):
    rx, ry, rz = (math.radians(a) for a in rot)
    return (Matrix.Rotation(rz, 4, "Z") @ Matrix.Rotation(ry, 4, "Y") @ Matrix.Rotation(rx, 4, "X"))


def catmull(points, samples_per_seg=6):
    pts = [V(p) for p in points]
    pts = [pts[0] * 2 - pts[1]] + pts + [pts[-1] * 2 - pts[-2]]
    out = []
    for i in range(1, len(pts) - 2):
        p0, p1, p2, p3 = pts[i - 1], pts[i], pts[i + 1], pts[i + 2]
        for s in range(samples_per_seg):
            t = s / samples_per_seg
            t2, t3 = t * t, t * t * t
            out.append(0.5 * ((2 * p1) + (-p0 + p2) * t + (2 * p0 - 5 * p1 + 4 * p2 - p3) * t2
                              + (-p0 + 3 * p1 - 3 * p2 + p3) * t3))
    out.append(pts[-2])
    return out


# --------------------------------------------------------------------------
# Kit
# --------------------------------------------------------------------------
class Builder:
    def __init__(self, name, detail_scale=1.0):
        self.name = name
        self.k = detail_scale          # scales bolt sizes, seam widths, etc.
        self.bm = bmesh.new()
        self._scratch = bpy.data.meshes.new(name + "_scratch")

    # ---- merge -----------------------------------------------------------
    def _merge(self, part, colour, smooth, mirror=False):
        for f in part.faces:
            if f.material_index == 0:
                f.material_index = pal(colour) + 1   # 0 = "use the part colour"
            f.smooth = smooth
        parts = [part]
        if mirror:
            m = part.copy()
            bmesh.ops.transform(m, matrix=Matrix.Scale(-1, 4, V((1, 0, 0))), verts=m.verts)
            bmesh.ops.reverse_faces(m, faces=m.faces)
            parts.append(m)
        for p in parts:
            p.to_mesh(self._scratch)
            p.free()
            self.bm.from_mesh(self._scratch)

    def _panel(self, bm, faces, seam):
        """Recessed seam line around each face: inset down, inset back up."""
        faces = [f for f in faces if f.is_valid]
        if not faces:
            return
        bmesh.ops.inset_individual(bm, faces=faces, thickness=seam, depth=-seam * 0.7, use_even_offset=True)
        bmesh.ops.inset_individual(bm, faces=faces, thickness=seam * 0.8, depth=seam * 0.7, use_even_offset=True)

    # ---- primitives --------------------------------------------------------
    def box(self, size, loc, rot=(0, 0, 0), colour="gunmetal", bevel=None, taper=None,
            panel=True, mirror=False, back_taper=None, matrix=None, greeble=None):
        bm = bmesh.new()
        bmesh.ops.create_cube(bm, size=1.0)
        for v in bm.verts:
            if taper and v.co.y < 0:          # front (-Y) face
                v.co.x *= taper[0]
                v.co.z *= taper[1]
            if back_taper and v.co.y > 0:
                v.co.x *= back_taper[0]
                v.co.z *= back_taper[1]
        bmesh.ops.scale(bm, vec=V(size), verts=bm.verts)
        smallest = min(size)
        b = min(smallest * 0.18, 0.12 * self.k * 3) if bevel is None else bevel
        big_faces = []
        if panel:
            areas = [f.calc_area() for f in bm.faces]
            amax = max(areas)
            big_faces = [f for f, a in zip(bm.faces, areas) if a > amax * 0.2]
        if b > 0:
            bmesh.ops.bevel(bm, geom=list(bm.edges), offset=b, segments=1, affect="EDGES",
                            profile=0.5, clamp_overlap=True)
        if panel and smallest > 0.08 * self.k:
            self._panel(bm, big_faces, min(smallest * 0.05, 0.05 * self.k))
        m = matrix if matrix is not None else Matrix.Translation(V(loc)) @ euler(rot)
        bmesh.ops.transform(bm, matrix=m, verts=bm.verts)
        self._merge(bm, colour, False, mirror)
        if greeble is None:
            greeble = panel and taper is None and back_taper is None
        if greeble:
            self._greeble(size, m, mirror, colour)

    def _greeble(self, size, m, mirror, colour):
        """Layer armour sub-plates, bolt rows and small vents over the large faces of a box."""
        sx, sy, sz = size
        faces = [
            (V((1, 0, 0)), V((0, 1, 0)), V((0, 0, 1)), sy, sz, sx / 2),
            (V((-1, 0, 0)), V((0, -1, 0)), V((0, 0, 1)), sy, sz, sx / 2),
            (V((0, 0, 1)), V((1, 0, 0)), V((0, 1, 0)), sx, sy, sz / 2),
            (V((0, -1, 0)), V((1, 0, 0)), V((0, 0, 1)), sx, sz, sy / 2),
            (V((0, 1, 0)), V((-1, 0, 0)), V((0, 0, 1)), sx, sz, sy / 2),
        ]
        k = self.k
        rot3 = m.to_3x3()
        for n, u, v, du, dv, off in faces:
            if min(du, dv) < 0.45 * k or du * dv < (0.8 * k) ** 2:
                continue
            for _ in range(RNG.randint(1, 3) if du * dv > (2.0 * k) ** 2 else 1):
                w = du * RNG.uniform(0.28, 0.6)
                h = dv * RNG.uniform(0.28, 0.6)
                cu = RNG.uniform(-1, 1) * (du - w) * 0.42
                cv = RNG.uniform(-1, 1) * (dv - h) * 0.42
                t = max(0.03 * k, min(w, h) * 0.07)
                centre = n * (off + t * 0.45) + u * cu + v * cv
                frame = Matrix((u, v, n)).transposed().to_4x4()
                accent = colour if RNG.random() < 0.7 else RNG.choice(["gunmetal", "dark", "steel"])
                self.box((w, h, t), None, colour=accent, panel=True, bevel=t * 0.35, greeble=False,
                         mirror=mirror, matrix=m @ Matrix.Translation(centre) @ frame)
                roll = RNG.random()
                top = n * (off + t * 0.95)
                if roll < 0.45:          # bolt row along the plate's top edge
                    a = m @ (top + u * (cu - w * 0.4) + v * (cv + h * 0.38))
                    c = m @ (top + u * (cu + w * 0.4) + v * (cv + h * 0.38))
                    self.bolts(a, c, max(2, int(w / (0.35 * k))), rot3 @ n, mirror=mirror)
                elif roll < 0.65:        # small louvred vent beside it
                    vc = m @ (n * (off + 0.01 * k) + u * (cu + w * 0.5 + 0.25 * k * 1.2) + v * cv)
                    if abs(cu + w * 0.5 + 0.3 * k) < du / 2 - 0.2 * k:
                        vm = Matrix.Translation(vc) @ (rot3 @ Matrix((u, n, v)).transposed()).to_4x4()
                        self._vent_m(vm, 0.4 * k, min(h, 0.5 * k), 3, mirror)
                elif roll < 0.8:         # hatch handle
                    a = m @ (top + u * (cu - w * 0.15) + v * (cv - h * 0.3) + n * 0.03 * k)
                    c = m @ (top + u * (cu + w * 0.15) + v * (cv - h * 0.3) + n * 0.03 * k)
                    self.rod(a, c, 0.025 * k, colour="steel", seg=6, mirror=mirror)

    def _vent_m(self, base, w, h, slats, mirror):
        self.box((w, 0.05 * self.k, h), None, colour="joint", panel=False, bevel=0.01 * self.k,
                 greeble=False, mirror=mirror, matrix=base)
        for i in range(slats):
            z = -h / 2 + h * (i + 0.5) / slats
            mm = base @ Matrix.Translation(V((0, 0.03 * self.k, z))) @ euler((35, 0, 0))
            self.box((w * 0.9, 0.015 * self.k, h / slats * 0.85), None, colour="dark", panel=False,
                     bevel=0, greeble=False, mirror=mirror, matrix=mm)

    def beam(self, p0, p1, w, h, colour="gunmetal", up=V((0, 0, 1)), taper=None, panel=True,
             mirror=False):
        """Box-section beam from p0 to p1 (w across, h along 'up')."""
        a, c = V(p0), V(p1)
        d = c - a
        rot = orient(d, up)
        # local box: x=w, y=h, z=length; reuse box() through a matrix
        bm_size = (w, h, d.length)
        mat = Matrix.Translation((a + c) * 0.5) @ rot @ euler((-90, 0, 0))
        # euler(-90 about X) maps the box's Y(length) to Z
        self.box((w, d.length, h), (0, 0, 0), colour=colour, taper=taper, panel=panel, mirror=mirror,
                 matrix=mat)

    def cyl(self, r, depth, loc, rot=(0, 0, 0), colour="dark", seg=16, r2=None, mirror=False,
            smooth=True, matrix=None, rings=0):
        bm = bmesh.new()
        bmesh.ops.create_cone(bm, cap_ends=True, cap_tris=False, segments=seg, radius1=r,
                              radius2=r if r2 is None else r2, depth=depth)
        if rings:
            for i in range(rings):
                z = -depth / 2 + depth * (i + 1) / (rings + 1)
                bmesh.ops.bisect_plane(bm, geom=bm.verts[:] + bm.edges[:] + bm.faces[:],
                                       plane_co=V((0, 0, z)), plane_no=V((0, 0, 1)))
        m = matrix if matrix is not None else Matrix.Translation(V(loc)) @ euler(rot)
        bmesh.ops.transform(bm, matrix=m, verts=bm.verts)
        self._merge(bm, colour, smooth, mirror)

    def rod(self, p0, p1, r, colour="steel", seg=12, r2=None, mirror=False, smooth=True):
        a, c = V(p0), V(p1)
        d = c - a
        m = Matrix.Translation((a + c) * 0.5) @ orient(d)
        self.cyl(r, d.length, None, colour=colour, seg=seg, r2=r2, mirror=mirror, smooth=smooth, matrix=m)

    def sphere(self, r, loc, scale=(1, 1, 1), colour="dark", seg=20, rings=12, mirror=False, rot=(0, 0, 0)):
        bm = bmesh.new()
        bmesh.ops.create_uvsphere(bm, u_segments=seg, v_segments=rings, radius=r)
        m = Matrix.Translation(V(loc)) @ euler(rot) @ Matrix.Diagonal((*scale, 1))
        bmesh.ops.transform(bm, matrix=m, verts=bm.verts)
        self._merge(bm, colour, True, mirror)

    def tube(self, points, radii, colour="rubber", seg=10, mirror=False, cap=True, smooth=True):
        """Swept tube along a polyline with per-point radius (parallel-transport frames)."""
        pts = [V(p) for p in points]
        n = len(pts)
        if callable(radii):
            radii = [radii(i / (n - 1)) for i in range(n)]
        elif isinstance(radii, (int, float)):
            radii = [float(radii)] * n
        bm = bmesh.new()
        tang = []
        for i in range(n):
            t = (pts[min(i + 1, n - 1)] - pts[max(i - 1, 0)]).normalized()
            tang.append(t)
        ref = V((0, 0, 1)) if abs(tang[0].z) < 0.9 else V((1, 0, 0))
        nrm = tang[0].cross(ref).normalized()
        rings = []
        for i in range(n):
            if i > 0:
                axis = tang[i - 1].cross(tang[i])
                if axis.length > 1e-6:
                    ang = tang[i - 1].angle(tang[i])
                    nrm = (Matrix.Rotation(ang, 3, axis.normalized()) @ nrm).normalized()
            bin_ = tang[i].cross(nrm).normalized()
            ring = []
            for s in range(seg):
                a = 2 * math.pi * s / seg
                ring.append(bm.verts.new(pts[i] + (nrm * math.cos(a) + bin_ * math.sin(a)) * radii[i]))
            rings.append(ring)
        for i in range(n - 1):
            for s in range(seg):
                s2 = (s + 1) % seg
                bm.faces.new((rings[i][s], rings[i][s2], rings[i + 1][s2], rings[i + 1][s]))
        if cap:
            bm.faces.new(list(reversed(rings[0])))
            bm.faces.new(rings[-1])
        bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
        self._merge(bm, colour, smooth, mirror)

    # ---- greebles ------------------------------------------------------------
    def bolts(self, p0, p1, count, normal, r=None, colour="steel", mirror=False):
        r = r or 0.045 * self.k
        a, c, nrm = V(p0), V(p1), V(normal).normalized()
        for i in range(count):
            t = 0.5 if count == 1 else i / (count - 1)
            p = a.lerp(c, t) + nrm * r * 0.25
            self.cyl(r, r * 0.9, None, colour=colour, seg=6, mirror=mirror, smooth=False,
                     matrix=Matrix.Translation(p) @ orient(nrm))

    def piston(self, p0, p1, r, mirror=False, housing="dark", rod="steel"):
        a, c = V(p0), V(p1)
        mid = a.lerp(c, 0.55)
        self.rod(a, mid, r, colour=housing, seg=12, mirror=mirror)
        self.rod(a.lerp(c, 0.5), c, r * 0.5, colour=rod, seg=10, mirror=mirror)
        self.rod(a.lerp(c, 0.48), a.lerp(c, 0.56), r * 1.18, colour="joint", seg=12, mirror=mirror)
        for p in (a, c):
            self.sphere(r * 1.05, tuple(p), colour="joint", seg=10, rings=6, mirror=mirror)

    def vent(self, loc, rot, w, h, slats=5, colour="dark", mirror=False):
        base = Matrix.Translation(V(loc)) @ euler(rot)
        self.box((w, 0.06 * self.k * 3, h), None, colour="joint", panel=False, bevel=0.01 * self.k,
                 mirror=mirror, matrix=base)
        for i in range(slats):
            z = -h / 2 + h * (i + 0.5) / slats
            m = base @ Matrix.Translation(V((0, -0.05 * self.k * 3, z))) @ euler((35, 0, 0))
            self.box((w * 0.92, 0.02 * self.k * 3, h / slats * 0.9), None, colour=colour,
                     panel=False, bevel=0, mirror=mirror, matrix=m)

    def lens(self, loc, direction, r, colour="red", mirror=False):
        d = V(direction).normalized()
        p = V(loc)
        self.cyl(r * 1.35, r * 1.2, None, colour="joint", seg=16, mirror=mirror,
                 matrix=Matrix.Translation(p) @ orient(d))
        self.cyl(r * 1.55, r * 0.25, None, colour="steel", seg=16, mirror=mirror,
                 matrix=Matrix.Translation(p - d * r * 0.45) @ orient(d))
        self.sphere(r, tuple(p + d * r * 0.45), colour=colour, seg=14, rings=8, mirror=mirror)

    def joint(self, loc, axis, r, width, colour="joint", mirror=False):
        a = V(axis).normalized()
        p = V(loc)
        self.cyl(r, width, None, colour=colour, seg=20, mirror=mirror, matrix=Matrix.Translation(p) @ orient(a))
        for s in (-1, 1):
            cap = p + a * (width / 2 + r * 0.05) * s
            self.cyl(r * 0.62, r * 0.12, None, colour="steel", seg=16, mirror=mirror,
                     matrix=Matrix.Translation(cap) @ orient(a))
            self.cyl(r * 0.25, r * 0.22, None, colour="dark", seg=8, mirror=mirror,
                     matrix=Matrix.Translation(cap + a * s * r * 0.1) @ orient(a))

    def hazard(self, loc, rot, length, height, blocks=6, mirror=False):
        base = Matrix.Translation(V(loc)) @ euler(rot)
        for i in range(blocks):
            x = -length / 2 + length * (i + 0.5) / blocks
            self.box((length / blocks, 0.02 * self.k * 3, height), None,
                     colour="hazard" if i % 2 == 0 else "joint", panel=False, bevel=0,
                     mirror=mirror, matrix=base @ Matrix.Translation(V((x, 0, 0))) @ euler((0, 25, 0)))

    def antenna(self, base, height, mirror=False):
        b = V(base)
        self.cyl(0.08 * self.k * 3, 0.12 * self.k * 3, tuple(b), colour="dark", seg=8, mirror=mirror)
        self.rod(b, b + V((0, 0, height)), 0.015 * self.k * 3, colour="steel", seg=6, mirror=mirror)
        self.sphere(0.03 * self.k * 3, tuple(b + V((0, 0, height))), colour="red", seg=8, rings=4, mirror=mirror)

    def muscle(self, p_start, p_end, bend, r, strands=5, colour="muscle", mirror=False, bulge=1.35):
        """A bundle of twisted strands around a core: synthetic-muscle limb."""
        a, c = V(p_start), V(p_end)
        mid = a.lerp(c, 0.5) + V(bend)
        path = catmull([a, mid, c], 8)
        prof = lambda t: r * (0.75 + (bulge - 0.75) * math.sin(math.pi * min(1, t * 1.1)) ** 1.5)
        self.tube(path, prof, colour="joint", seg=12, mirror=mirror)
        n = len(path)
        for s in range(strands):
            phase = 2 * math.pi * s / strands
            pts, rad = [], []
            for i, p in enumerate(path):
                t = i / (n - 1)
                tan = (path[min(i + 1, n - 1)] - path[max(i - 1, 0)]).normalized()
                side = tan.cross(V((0, 0, 1)) if abs(tan.z) < 0.95 else V((1, 0, 0))).normalized()
                up = side.cross(tan).normalized()
                ang = phase + t * 1.4
                off = (side * math.cos(ang) + up * math.sin(ang)) * prof(t) * 0.62
                pts.append(p + off)
                rad.append(prof(t) * 0.48 * (0.6 + 0.4 * math.sin(math.pi * t)))
            self.tube(pts, rad, colour=colour, seg=8, mirror=mirror)
        # strap bands
        for t in (0.18, 0.82):
            i = int(t * (n - 1))
            tan = (path[min(i + 1, n - 1)] - path[max(i - 1, 0)]).normalized()
            self.cyl(prof(t) * 1.12, r * 0.35, None, colour="steel", seg=16, mirror=mirror,
                     matrix=Matrix.Translation(path[i]) @ orient(tan))

    # ---- finish --------------------------------------------------------------
    def finish(self, camo_scale=1.0):
        bmesh.ops.remove_doubles(self.bm, verts=self.bm.verts, dist=0.0002)
        mesh = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        bpy.data.meshes.remove(self._scratch)

        col = mesh.color_attributes.new(name="Col", type="BYTE_COLOR", domain="CORNER")
        for poly in mesh.polygons:
            key = KEYS[max(0, min(poly.material_index - 1, len(KEYS) - 1))]
            if key in CAMO:
                cnt = poly.center * camo_scale
                q = (math.floor(cnt.x * 1.1), math.floor(cnt.y * 0.8), math.floor(cnt.z * 1.4))
                h = hash3(*q, seed=7)
                h2 = hash3(q[0] // 2, q[1] // 2, q[2] // 2, seed=3)
                idx = int((h * 0.45 + h2 * 0.55) * len(CAMO[key])) % len(CAMO[key])
                c = CAMO[key][idx]
            else:
                c = PALETTE[key]
            for li in poly.loop_indices:
                col.data[li].color = (c[0], c[1], c[2], 1.0)
            poly.material_index = 0
        mesh.color_attributes.active_color = col

        obj = bpy.data.objects.new(self.name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        mat = bpy.data.materials.get("MachinePaint") or bpy.data.materials.new("MachinePaint")
        mesh.materials.append(mat)

        bpy.ops.object.select_all(action="DESELECT")
        obj.select_set(True)
        bpy.context.view_layer.objects.active = obj
        bpy.ops.object.mode_set(mode="EDIT")
        bpy.ops.mesh.select_all(action="SELECT")
        bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.004,
                                 area_weight=0.0, scale_to_bounds=False)
        bpy.ops.uv.pack_islands(margin=0.004)
        bpy.ops.object.mode_set(mode="OBJECT")
        return obj


# --------------------------------------------------------------------------
# Juggernaut: heavy bipedal artillery walker (~10 m).  Front faces -Y.
# --------------------------------------------------------------------------
def build_juggernaut():
    b = Builder("Juggernaut", detail_scale=1.0)
    HZ = 7.0  # hull centre height

    # --- hull core and layered armour
    b.box((3.8, 5.2, 2.3), (0, 0.4, HZ), colour="camo_grey", bevel=0.2)
    b.box((3.3, 3.8, 0.55), (0, 0.6, HZ + 1.35), colour="camo_grey", taper=(0.8, 1.0))
    b.box((2.4, 2.4, 0.35), (0, 1.0, HZ + 1.78), colour="gunmetal")
    b.box((0.55, 4.6, 1.9), (2.15, 0.4, HZ - 0.1), rot=(0, 10, 0), colour="camo_grey", mirror=True)
    b.box((0.4, 2.0, 1.0), (2.45, -1.3, HZ - 0.7), rot=(0, 18, 0), colour="camo_grey", mirror=True)
    b.box((3.0, 2.6, 0.9), (0, 0.9, HZ - 1.45), colour="dark", taper=(0.85, 1))          # belly
    for y in (-1.4, 0.0, 1.4, 2.6):
        b.bolts((-1.6, y, HZ + 1.17), (1.6, y, HZ + 1.17), 7, (0, 0, 1))
    b.bolts((1.95, -1.6, HZ + 0.8), (1.95, 2.4, HZ + 0.8), 8, (1, 0, 0), mirror=True)
    b.hazard((0, -1.75, HZ + 1.2), (0, 0, 0), 2.6, 0.22, blocks=8)

    # --- sensor head with visor, lens cluster and crest
    b.box((2.5, 3.6, 1.6), (0, -2.9, HZ + 0.15), colour="camo_grey", taper=(0.62, 0.55), bevel=0.15)
    b.box((1.9, 2.4, 0.6), (0, -2.8, HZ - 0.85), colour="dark", taper=(0.55, 0.6))      # chin
    b.box((1.7, 0.12, 0.22), (0, -4.62, HZ + 0.2), colour="red", panel=False, bevel=0.02)  # visor slit
    b.box((0.7, 0.9, 0.35), (0.62, -3.2, HZ + 0.95), rot=(0, 0, 0), colour="steel", mirror=True)
    b.lens((0.45, -4.55, HZ - 0.25), (0, -1, -0.1), 0.12, colour="red", mirror=True)
    b.lens((0, -4.55, HZ - 0.32), (0, -1, -0.1), 0.17, colour="amber")
    b.box((0.18, 2.6, 0.55), (0, -2.6, HZ + 1.15), colour="gunmetal", taper=(1, 0.3))    # crest
    b.box((1.3, 1.1, 0.12), (0, -2.0, HZ + 0.98), rot=(-10, 0, 0), colour="glass", panel=False)  # hatch
    b.bolts((-0.6, -1.45, HZ + 1.0), (0.6, -1.45, HZ + 1.0), 5, (0, 0, 1))
    # neck pistons
    b.piston((0.55, -1.6, HZ - 0.9), (0.45, -2.8, HZ - 0.6), 0.12, mirror=True)
    b.tube(catmull([(0.95, -1.4, HZ - 0.4), (1.2, -2.2, HZ - 0.9), (0.9, -3.4, HZ - 0.6)], 6),
           0.07, colour="rubber", seg=8, mirror=True)

    # --- coilgun on the right shoulder
    gx, gz = 2.9, HZ + 1.7
    b.joint((2.4, 0.3, gz - 0.25), (1, 0, 0), 0.55, 0.7)
    b.box((1.2, 2.4, 1.1), (gx, 0.2, gz), colour="camo_grey")
    b.vent((gx + 0.62, 0.3, gz), (0, 0, 90), 1.6, 0.7, slats=6)
    for dz in (-0.17, 0.17):                                                              # twin rails
        b.box((0.24, 7.6, 0.16), (gx, -4.4, gz + dz), colour="steel", panel=False, bevel=0.03)
    b.box((0.12, 7.2, 0.12), (gx, -4.2, gz), colour="joint", panel=False, bevel=0.0)
    for i in range(9):                                                                     # coils
        y = -1.6 - i * 0.62
        b.cyl(0.36, 0.16, (gx, y, gz), rot=(90, 0, 0), colour="bronze" if i % 2 else "dark", seg=12)
    for i in range(6):                                                                     # fins
        b.box((0.9, 0.05, 0.7), (gx, -1.0 - i * 0.18, gz + 0.1), colour="steel", panel=False, bevel=0)
    b.box((0.55, 0.7, 0.62), (gx, -8.1, gz), colour="dark", taper=(0.7, 0.7))            # muzzle
    b.tube(catmull([(gx - 0.5, 0.9, gz - 0.3), (gx - 0.2, -0.6, gz - 0.55), (gx, -1.5, gz - 0.35)], 6),
           0.08, colour="rubber", seg=8)

    # --- sensor array on the left shoulder (folding radar panel + masts)
    b.joint((-2.3, 0.9, gz - 0.3), (1, 0, 0), 0.4, 0.5)
    b.beam((-2.4, 0.9, gz - 0.1), (-3.1, 0.9, gz + 0.9), 0.3, 0.3, colour="dark")
    b.box((0.18, 2.6, 1.6), (-3.2, 0.9, gz + 1.3), rot=(0, -15, 0), colour="camo_grey")
    for i in range(4):
        b.box((0.05, 2.3, 0.05), (-3.08, 0.9, gz + 0.8 + i * 0.32), rot=(0, -15, 0), colour="joint",
              panel=False, bevel=0)
    b.antenna((-1.4, 2.4, HZ + 1.95), 1.8)
    b.antenna((-0.9, 2.7, HZ + 1.95), 1.2)

    # --- missile racks on the back
    for side in (1,):
        b.box((1.3, 1.6, 1.1), (1.05, 2.3, HZ + 2.15), colour="olive", mirror=True)
        for ix in range(3):
            for iz in range(2):
                b.cyl(0.16, 0.25, (0.7 + ix * 0.35, 1.48, HZ + 1.95 + iz * 0.38), rot=(90, 0, 0),
                      colour="joint", seg=10, mirror=True)
                b.cyl(0.08, 0.1, (0.7 + ix * 0.35, 1.36, HZ + 1.95 + iz * 0.38), rot=(90, 0, 0),
                      colour="red", seg=8, mirror=True)

    # --- rear engine: vents, exhausts, cooling fins
    b.box((2.8, 1.6, 1.6), (0, 3.4, HZ + 0.1), colour="dark", back_taper=(0.85, 0.8))
    b.vent((0, 4.22, HZ + 0.4), (0, 0, 180), 2.0, 0.8, slats=7)
    for x in (-0.75, 0.75):
        b.cyl(0.38, 0.9, (x, 4.3, HZ - 0.45), rot=(90, 0, 0), colour="joint", seg=16, r2=0.3)
        b.cyl(0.25, 0.92, (x, 4.31, HZ - 0.45), rot=(90, 0, 0), colour="orange", seg=12)
    for i in range(7):
        b.box((0.05, 1.2, 0.5), (-0.9 + i * 0.3, 3.2, HZ + 1.05), colour="steel", panel=False, bevel=0)

    # --- legs (mirrored)
    hip = V((2.35, 0.6, HZ - 1.3))
    knee = V((2.55, -1.2, 3.9))
    ankle = V((2.55, 1.0, 1.9))
    foot = V((2.55, -0.1, 0.55))
    b.joint(tuple(hip), (1, 0, 0), 0.95, 1.1, mirror=True)
    b.beam(tuple(hip + V((0.15, 0, 0))), tuple(knee), 1.15, 1.35, colour="camo_grey", mirror=True)
    b.box((1.45, 2.2, 0.35), tuple(hip.lerp(knee, 0.5) + V((0.1, -0.45, 0.35))), rot=(-48, 0, 0),
          colour="camo_grey", mirror=True)                                                       # thigh plate
    b.joint(tuple(knee), (1, 0, 0), 0.7, 1.25, mirror=True)
    b.box((1.2, 0.5, 1.0), tuple(knee + V((0, -0.55, 0.15))), rot=(-20, 0, 0), colour="steel",
          mirror=True)                                                                           # knee cap
    b.beam(tuple(knee), tuple(ankle), 0.75, 0.9, colour="dark", mirror=True)
    b.box((1.15, 0.45, 2.1), tuple(knee.lerp(ankle, 0.5) + V((0, -0.45, 0.1))), rot=(-42, 0, 0),
          colour="camo_grey", mirror=True)                                                       # greave
    b.piston(tuple(hip + V((0.65, -0.3, -0.5))), tuple(knee.lerp(ankle, 0.35) + V((0.5, 0, 0))), 0.16,
             mirror=True)
    b.piston(tuple(hip + V((-0.55, 0.2, -0.6))), tuple(knee.lerp(ankle, 0.3) + V((-0.45, 0, 0))), 0.14,
             mirror=True)
    b.joint(tuple(ankle), (1, 0, 0), 0.55, 1.0, mirror=True)
    b.beam(tuple(ankle), tuple(foot + V((0, 0, 0.3))), 0.6, 0.7, colour="gunmetal", mirror=True)
    b.piston(tuple(ankle + V((0, 0.5, 0.2))), tuple(foot + V((0, 1.3, 0.45))), 0.12, mirror=True)
    b.tube(catmull([tuple(hip + V((0.5, 0.6, 0))), tuple(knee + V((0.45, 0.4, 0.2))),
                    tuple(ankle + V((0.4, -0.1, 0.4)))], 6), 0.09, colour="rubber", seg=8, mirror=True)
    # foot: sole, toes with knuckles and claws, heel spur
    b.box((2.0, 2.6, 0.5), tuple(foot + V((0, -0.2, -0.25))), colour="gunmetal", taper=(0.85, 0.8),
          mirror=True)
    b.box((1.4, 1.6, 0.35), tuple(foot + V((0, 0.1, 0.2))), colour="camo_grey", mirror=True)
    for dx in (-0.62, 0.0, 0.62):
        base = foot + V((dx, -1.45, -0.2))
        b.joint(tuple(base), (1, 0, 0), 0.2, 0.42, mirror=True)
        b.box((0.42, 0.9, 0.36), tuple(base + V((0, -0.5, -0.05))), colour="steel", taper=(0.8, 0.7),
              mirror=True)
        b.box((0.3, 0.55, 0.28), tuple(base + V((0, -1.15, -0.12))), rot=(12, 0, 0), colour="dark",
              taper=(0.4, 0.3), mirror=True)
    b.box((0.5, 1.1, 0.4), tuple(foot + V((0, 1.5, -0.25))), colour="steel", back_taper=(0.5, 0.5),
          mirror=True)
    b.bolts(tuple(foot + V((-0.8, -1.2, 0.02))), tuple(foot + V((0.8, -1.2, 0.02))), 6, (0, 0, 1),
            mirror=True)
    return b.finish(camo_scale=1.0)


# --------------------------------------------------------------------------
# Colossus: six-legged siege walker (~13 m)
# --------------------------------------------------------------------------
def build_colossus():
    b = Builder("Colossus", detail_scale=1.3)
    CZ = 9.0
    # stacked octagonal core
    b.cyl(2.6, 1.4, (0, 0, CZ - 1.6), colour="dark", seg=8, r2=3.4, smooth=False)
    b.cyl(3.4, 2.0, (0, 0, CZ), colour="camo_sand", seg=8, smooth=False, rings=2)
    b.cyl(3.4, 1.0, (0, 0, CZ + 1.5), colour="camo_sand", seg=8, r2=2.5, smooth=False)
    b.cyl(2.5, 0.4, (0, 0, CZ + 2.2), colour="gunmetal", seg=8, smooth=False)
    for i in range(8):                                                                   # armour plates
        a = math.radians(22.5 + i * 45)
        d = V((math.cos(a), math.sin(a), 0))
        p = d * 3.45 + V((0, 0, CZ))
        b.box((2.2, 0.3, 1.7), None, colour="camo_sand",
              matrix=Matrix.Translation(p) @ Matrix.Rotation(a + math.pi / 2, 4, "Z") @ euler((8, 0, 0)))
        b.bolts(p + d * 0.17 + V((-0.0, 0, 0.75)) + d.cross(V((0, 0, 1))) * 0.9,
                p + d * 0.17 + V((0, 0, 0.75)) - d.cross(V((0, 0, 1))) * 0.9, 5, d, r=0.07)
    for i in range(8):                                                                   # vent ring
        a = math.radians(i * 45)
        p = V((math.cos(a) * 2.95, math.sin(a) * 2.95, CZ + 1.55))
        b.vent(tuple(p), (0, 0, math.degrees(a) - 90 + 180), 1.2, 0.45, slats=4)
    # turret dome + twin cannons + sensor mast
    b.sphere(1.8, (0, 0.4, CZ + 2.5), scale=(1, 1, 0.55), colour="camo_sand", seg=24, rings=12)
    b.cyl(1.9, 0.3, (0, 0.4, CZ + 2.35), colour="dark", seg=24)
    for x in (-0.55, 0.55):
        b.cyl(0.18, 4.2, (x, -2.6, CZ + 2.75), rot=(90, 0, 0), colour="steel", seg=12, rings=3)
        b.cyl(0.28, 0.6, (x, -4.6, CZ + 2.75), rot=(90, 0, 0), colour="dark", seg=12)
    b.box((1.8, 1.4, 0.8), (0, -0.9, CZ + 2.75), colour="gunmetal")
    b.cyl(0.12, 2.4, (0.8, 1.4, CZ + 3.8), colour="steel", seg=8)
    b.box((0.9, 0.12, 0.5), (0.8, 1.4, CZ + 5.0), colour="dark")
    b.lens((0.8, 1.32, CZ + 5.0), (0, -1, 0), 0.12, colour="amber")
    b.antenna((-0.9, 1.6, CZ + 3.1), 2.6)
    # cockpit pod
    b.box((2.6, 4.0, 1.9), (0, -4.3, CZ - 0.2), colour="camo_sand", taper=(0.55, 0.5), bevel=0.2)
    b.box((1.8, 0.12, 0.25), (0, -6.28, CZ - 0.1), colour="amber", panel=False, bevel=0.02)
    b.lens((0.55, -6.2, CZ - 0.55), (0, -1, -0.2), 0.14, colour="red", mirror=True)
    b.box((1.5, 1.4, 0.12), (0, -3.6, CZ + 0.78), rot=(-8, 0, 0), colour="glass", panel=False)
    b.hazard((0, -2.45, CZ + 0.6), (0, 0, 0), 2.2, 0.25, blocks=8)
    b.piston((0.9, -2.2, CZ - 1.3), (0.7, -3.6, CZ - 1.0), 0.18, mirror=True)
    # rear reactor
    b.box((2.4, 2.2, 2.0), (0, 3.6, CZ - 0.2), colour="dark", back_taper=(0.8, 0.8))
    for i in range(9):
        b.box((0.06, 1.6, 1.8), (-1.0 + i * 0.25, 4.0, CZ - 0.2), colour="steel", panel=False, bevel=0)
    b.cyl(0.5, 0.4, (0, 4.85, CZ + 0.3), rot=(90, 0, 0), colour="cyan", seg=16)
    # underside lights & winch
    for i in range(4):
        a = math.radians(45 + i * 90)
        b.lens((math.cos(a) * 1.8, math.sin(a) * 1.8, CZ - 2.35), (0, 0, -1), 0.15, colour="white")
    b.cyl(0.35, 1.4, (0, 0, CZ - 2.4), rot=(0, 90, 0), colour="hazard", seg=12)

    # legs: 3 per side, mirrored
    for yaw in (-38.0, 0.0, 38.0):
        a = math.radians(yaw)
        d = V((math.cos(a), math.sin(a), 0))
        hip = d * 3.4 + V((0, 0, CZ - 0.4))
        knee = d * 7.4 + V((0, 0, CZ + 3.2))
        ank = d * 10.4 + V((0, 0, 2.2))
        toe = d * 11.0 + V((0, 0, 0.35))
        b.box((1.6, 1.4, 1.6), tuple(hip - d * 0.2), colour="dark", mirror=True)
        b.joint(tuple(hip), d.cross(V((0, 0, 1))), 0.85, 1.3, mirror=True)
        b.beam(tuple(hip), tuple(knee), 0.95, 1.2, colour="camo_sand", mirror=True)
        b.box((0.3, 2.6, 1.3), tuple(hip.lerp(knee, 0.55) + V((0, 0, 0.75))), None, colour="steel",
              mirror=True, matrix=Matrix.Translation(hip.lerp(knee, 0.55) + V((0, 0, 0.72))) @
              orient(knee - hip, V((0, 0, 1))) @ euler((90, 0, 0)), panel=True)
        b.piston(tuple(hip + V((0, 0, -0.7))), tuple(hip.lerp(knee, 0.7) + V((0, 0, -0.6))), 0.22, mirror=True)
        b.joint(tuple(knee), d.cross(V((0, 0, 1))), 0.75, 1.4, mirror=True)
        b.beam(tuple(knee), tuple(ank), 0.8, 0.95, colour="gunmetal", mirror=True)
        for t in (0.25, 0.5, 0.75):                                                        # armour sleeves
            p = knee.lerp(ank, t)
            b.box((1.15, 0.9, 1.25), None, colour="camo_sand", mirror=True,
                  matrix=Matrix.Translation(p) @ orient(ank - knee, d) @ euler((90, 0, 0)))
        b.piston(tuple(knee + V((0, 0, 0.8))), tuple(knee.lerp(ank, 0.6) + d * 0.6), 0.18, mirror=True)
        b.tube(catmull([tuple(hip + V((0, 0, 0.9))), tuple(knee + V((0, 0, 1.0))),
                        tuple(knee.lerp(ank, 0.5) + d * 0.7)], 6), 0.1, colour="rubber", seg=8, mirror=True)
        b.joint(tuple(ank), d.cross(V((0, 0, 1))), 0.5, 1.0, mirror=True)
        # spiked tri-claw foot
        b.cyl(0.9, 0.45, tuple(toe + V((0, 0, 0.0))), colour="dark", seg=10, r2=0.7, mirror=True)
        b.rod(tuple(ank), tuple(toe + V((0, 0, 0.2))), 0.4, colour="gunmetal", seg=10, mirror=True)
        for k in range(3):
            ca = a + math.radians(-70 + k * 70)
            cd = V((math.cos(ca), math.sin(ca), 0))
            b.rod(tuple(toe + cd * 0.6 + V((0, 0, 0.2))), tuple(toe + cd * 1.5 + V((0, 0, -0.3))),
                  0.16, colour="steel", seg=6, r2=0.02, mirror=True, smooth=False)
    return b.finish(camo_scale=0.6)


# --------------------------------------------------------------------------
# Strider: organic-legged recon walker (~5.5 m)
# --------------------------------------------------------------------------
def build_strider():
    b = Builder("Strider", detail_scale=0.55)
    PZ = 4.35
    # faceted armoured pod
    b.box((2.2, 3.4, 1.5), (0, 0.1, PZ), colour="camo_sand", taper=(0.55, 0.6), back_taper=(0.8, 0.75),
          bevel=0.22)
    b.box((1.6, 2.2, 0.35), (0, 0.4, PZ + 0.88), colour="camo_sand", taper=(0.8, 1))
    b.box((0.9, 1.0, 0.18), (0, 0.6, PZ + 1.12), colour="gunmetal")                     # hatch
    b.rod((-0.3, 0.15, PZ + 1.25), (0.3, 0.15, PZ + 1.25), 0.03, colour="steel")
    b.box((0.35, 2.6, 1.0), (1.12, 0.2, PZ - 0.05), rot=(0, 12, 0), colour="camo_sand", mirror=True)
    b.bolts((1.3, -0.8, PZ + 0.35), (1.3, 1.2, PZ + 0.35), 6, (1, 0, 0), r=0.035, mirror=True)
    b.box((1.7, 1.6, 0.6), (0, 0.4, PZ - 0.95), colour="dark", taper=(0.8, 1))           # belly
    b.hazard((0, -0.9, PZ + 0.95), (0, 0, 0), 1.2, 0.12, blocks=6)
    # sensor cluster
    b.box((0.9, 0.6, 0.7), (0, -1.75, PZ - 0.05), colour="dark")
    b.lens((0, -2.08, PZ + 0.02), (0, -1, 0), 0.17, colour="red")
    b.lens((0.3, -2.02, PZ - 0.25), (0, -1, 0), 0.07, colour="amber", mirror=True)
    b.antenna((0.55, 1.2, PZ + 0.75), 1.4)
    b.sphere(0.22, (-0.5, 1.1, PZ + 0.85), colour="white", seg=12, rings=8)
    # side autocannons
    b.box((0.35, 0.8, 0.35), (1.25, -0.8, PZ - 0.55), colour="gunmetal", mirror=True)
    b.cyl(0.07, 1.1, (1.25, -1.6, PZ - 0.55), rot=(90, 0, 0), colour="steel", seg=10, rings=2, mirror=True)
    b.cyl(0.1, 0.2, (1.25, -2.12, PZ - 0.55), rot=(90, 0, 0), colour="dark", seg=10, mirror=True)
    # hip block and tail cable
    b.box((2.0, 1.0, 0.7), (0, 0.6, PZ - 1.35), colour="gunmetal")
    b.tube(catmull([(0, 1.5, PZ - 0.9), (0, 2.3, PZ - 1.6), (0, 2.5, 2.2), (0.1, 2.1, 1.1)], 6),
           lambda t: 0.17 - 0.06 * t, colour="muscle", seg=10)
    # organic legs (backwards knee)
    hip = V((1.0, 0.6, PZ - 1.45))
    knee = V((1.35, -0.85, 2.55))
    ank = V((1.45, 0.45, 0.95))
    foot = V((1.45, -0.05, 0.12))
    b.joint(tuple(hip), (1, 0, 0), 0.38, 0.5, mirror=True)
    b.muscle(tuple(hip), tuple(knee), (0.1, -0.35, 0.25), 0.32, strands=5, mirror=True)
    b.sphere(0.3, tuple(knee), colour="joint", seg=16, rings=10, mirror=True)
    b.box((0.45, 0.35, 0.5), tuple(knee + V((0, -0.25, 0.05))), rot=(-25, 0, 0), colour="sand", mirror=True)
    b.muscle(tuple(knee), tuple(ank), (0.05, 0.25, 0.15), 0.22, strands=4, mirror=True, bulge=1.25)
    b.sphere(0.2, tuple(ank), colour="joint", seg=12, rings=8, mirror=True)
    b.muscle(tuple(ank), tuple(foot + V((0, 0, 0.12))), (0, -0.12, 0), 0.15, strands=3, mirror=True,
             bulge=1.1)
    b.cyl(0.32, 0.18, tuple(foot), colour="dark", seg=12, r2=0.22, mirror=True)
    for k in range(3):                                                                    # claws
        ca = math.radians(-90 - 40 + k * 40)
        cd = V((math.cos(ca), math.sin(ca), 0))
        b.rod(tuple(foot + cd * 0.15 + V((0, 0, 0.02))), tuple(foot + cd * 0.48 + V((0, 0, -0.1))),
              0.06, colour="steel", seg=6, r2=0.01, mirror=True, smooth=False)
    b.tube(catmull([(0.8, 0.1, PZ - 1.0), (1.3, -0.4, 3.3), tuple(knee + V((0.25, 0.1, 0.2)))], 6),
           0.05, colour="rubber", seg=8, mirror=True)
    return b.finish(camo_scale=2.0)


# --------------------------------------------------------------------------
# Skitter: four-legged maintenance drone (~1.1 m)
# --------------------------------------------------------------------------
def build_skitter():
    b = Builder("Skitter", detail_scale=0.18)
    BZ = 0.72
    b.cyl(0.34, 0.18, (0, 0, BZ), colour="gunmetal", seg=6, smooth=False, rings=1)
    b.cyl(0.30, 0.10, (0, 0, BZ + 0.14), colour="dark", seg=6, r2=0.22, smooth=False)
    b.cyl(0.26, 0.10, (0, 0, BZ - 0.13), colour="dark", seg=6, r2=0.32, smooth=False)
    for i in range(6):
        a = math.radians(30 + i * 60)
        d = V((math.cos(a), math.sin(a), 0))
        b.box((0.30, 0.04, 0.14), None, colour="orange" if i % 3 == 0 else "gunmetal",
              matrix=Matrix.Translation(d * 0.315 + V((0, 0, BZ))) @ Matrix.Rotation(a + math.pi / 2, 4, "Z"))
    # sensor turret
    b.sphere(0.13, (0, -0.05, BZ + 0.24), scale=(1, 1, 0.8), colour="gunmetal", seg=16, rings=10)
    b.lens((0, -0.17, BZ + 0.25), (0, -1, 0), 0.04, colour="cyan")
    b.lens((0.06, -0.15, BZ + 0.2), (0, -1, 0), 0.015, colour="red", mirror=True)
    b.antenna((0.12, 0.12, BZ + 0.19), 0.25)
    b.vent((0, 0.31, BZ), (0, 0, 180), 0.2, 0.1, slats=3)
    b.bolts((-0.15, -0.28, BZ + 0.09), (0.15, -0.28, BZ + 0.09), 4, (0, 0, 1), r=0.012)
    # four legs
    for yaw in (40.0, -40.0):
        a = math.radians(yaw)
        d = V((math.cos(a), math.sin(a), 0))
        sh = d * 0.3 + V((0, 0, BZ - 0.02))
        kn = d * 0.58 + V((0, 0, BZ + 0.22))
        an = d * 0.82 + V((0, 0, 0.25))
        tip = d * 0.9 + V((0, 0, 0.0))
        b.joint(tuple(sh), d.cross(V((0, 0, 1))), 0.055, 0.09, mirror=True)
        b.beam(tuple(sh), tuple(kn), 0.06, 0.08, colour="gunmetal", mirror=True)
        b.piston(tuple(sh + V((0, 0, -0.05))), tuple(sh.lerp(kn, 0.75) + V((0, 0, -0.03))), 0.015, mirror=True)
        b.joint(tuple(kn), d.cross(V((0, 0, 1))), 0.045, 0.08, mirror=True)
        b.beam(tuple(kn), tuple(an), 0.05, 0.06, colour="dark", mirror=True)
        b.box((0.07, 0.05, 0.16), tuple(kn.lerp(an, 0.4) + d * 0.02), None, colour="orange", mirror=True,
              matrix=Matrix.Translation(kn.lerp(an, 0.4) + d * 0.03) @ orient(an - kn, d) @ euler((90, 0, 0)))
        b.joint(tuple(an), d.cross(V((0, 0, 1))), 0.035, 0.07, mirror=True)
        b.rod(tuple(an), tuple(tip), 0.03, colour="steel", seg=8, r2=0.008, mirror=True)
        b.tube(catmull([tuple(sh + V((0, 0, 0.05))), tuple(kn + V((0, 0, 0.04))), tuple(an.lerp(kn, 0.5))], 5),
               0.01, colour="rubber", seg=6, mirror=True)
    return b.finish(camo_scale=8.0)


# --------------------------------------------------------------------------
def export(obj):
    os.makedirs(EXPORT_DIR, exist_ok=True)
    bpy.ops.object.select_all(action="DESELECT")
    obj.select_set(True)
    bpy.context.view_layer.objects.active = obj
    path = os.path.join(EXPORT_DIR, obj.name + ".fbx")
    bpy.ops.export_scene.fbx(
        filepath=path, use_selection=True, object_types={"MESH"},
        apply_scale_options="FBX_SCALE_ALL", axis_forward="-Z", axis_up="Y",
        bake_space_transform=True, mesh_smooth_type="FACE", colors_type="SRGB",
        use_mesh_modifiers=True, add_leaf_bones=False, bake_anim=False)
    tris = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    d = obj.dimensions
    print(f"[EcoWash] exported {obj.name}: {tris} tris, {d.x:.1f} x {d.y:.1f} x {d.z:.1f} m -> {path}")


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.context.scene.unit_settings.system = "METRIC"
    machines = [build_juggernaut(), build_colossus(), build_strider(), build_skitter()]
    for obj in machines:
        export(obj)
    for i, obj in enumerate(machines):
        obj.location.x = i * 25.0  # spread out in the .blend for viewing
    os.makedirs(os.path.dirname(BLEND_OUT), exist_ok=True)
    bpy.ops.wm.save_as_mainfile(filepath=BLEND_OUT)
    print("[EcoWash] saved", BLEND_OUT)


if __name__ == "__main__":
    main()
