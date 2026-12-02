"""
EcoWash - indoor restoration hangar generator (Blender 4.x / 5.x)

Builds the wash-bay hangar as a handful of FBX meshes (so Unity can cull them):

    Assets/EcoWash/Models/Hangar/Hangar_Floor.fbx
    Assets/EcoWash/Models/Hangar/Hangar_Walls.fbx
    Assets/EcoWash/Models/Hangar/Hangar_Roof.fbx
    Assets/EcoWash/Models/Hangar/Hangar_Props.fbx

Style: cold blue-grey industrial steel, heavy wall panelling, catwalks with railings,
stairs, an X-braced blast door, lit control-room windows, pipe runs and roof trusses.

Vertex colour alpha marks emissive surfaces (alpha 0 = fully lit-up), which the
EcoWash/Environment shader reads.

Run from the EcoWash project folder:
    /Applications/Blender.app/Contents/MacOS/Blender --background --factory-startup \
        --python Tools/Blender/build_hangar.py
"""

import math
import os
import sys

import bpy
from mathutils import Matrix, Vector

sys.path.insert(0, os.path.dirname(os.path.abspath(__file__)))
import build_machines as kit  # noqa: E402

V = Vector
HERE = os.path.dirname(os.path.abspath(__file__))
EXPORT_DIR = os.path.join(kit.PROJECT, "Assets", "EcoWash", "Models", "Hangar")

# extend the palette with the hangar's cold steel tones (and emissive lights)
kit.PALETTE.update({
    "wall": (0.36, 0.41, 0.48),
    "wall_dark": (0.20, 0.23, 0.28),
    "wall_light": (0.52, 0.57, 0.63),
    "concrete": (0.30, 0.32, 0.35),
    "concrete_dark": (0.22, 0.24, 0.27),
    "paint_yellow": (0.80, 0.62, 0.12),
    "rail": (0.55, 0.60, 0.66),
    "grate": (0.12, 0.14, 0.17),
    "pipe": (0.40, 0.45, 0.50),
    "pipe_blue": (0.18, 0.36, 0.55),
    "pipe_green": (0.22, 0.42, 0.30),
    "lamp": (0.80, 0.92, 1.00),       # emissive
    "window": (0.55, 0.80, 0.95),     # emissive
    "screen": (0.20, 0.90, 0.60),     # emissive
})
kit.KEYS[:] = list(kit.PALETTE.keys())
EMISSIVE = {"lamp": 0.0, "window": 0.15, "screen": 0.2, "red": 0.3, "cyan": 0.1, "amber": 0.3}

W, D, H = 88.0, 76.0, 28.0          # interior width (x), depth (y), height
HX, HY = W / 2, D / 2


class HBuilder(kit.Builder):
    """Builder with a plain finish (no UV unwrap) and emissive alpha."""

    def finish_env(self):
        import bmesh  # noqa
        mesh = bpy.data.meshes.new(self.name)
        self.bm.to_mesh(mesh)
        self.bm.free()
        bpy.data.meshes.remove(self._scratch)
        col = mesh.color_attributes.new(name="Col", type="BYTE_COLOR", domain="CORNER")
        for poly in mesh.polygons:
            key = kit.KEYS[max(0, min(poly.material_index - 1, len(kit.KEYS) - 1))]
            c = kit.PALETTE[key] if key not in kit.CAMO else kit.CAMO[key][0]
            a = EMISSIVE.get(key, 1.0)
            for li in poly.loop_indices:
                col.data[li].color = (c[0], c[1], c[2], a)
            poly.material_index = 0
        mesh.color_attributes.active_color = col
        obj = bpy.data.objects.new(self.name, mesh)
        bpy.context.scene.collection.objects.link(obj)
        mat = bpy.data.materials.get("HangarPaint") or bpy.data.materials.new("HangarPaint")
        mesh.materials.append(mat)
        return obj


# --------------------------------------------------------------------------
def railing(b, p0, p1, h=1.1, posts_every=2.0):
    a, c = V(p0), V(p1)
    d = c - a
    n = max(1, int(d.length / posts_every))
    for i in range(n + 1):
        p = a.lerp(c, i / n)
        b.rod(p, p + V((0, 0, h)), 0.04, colour="rail", seg=6)
    b.rod(a + V((0, 0, h)), c + V((0, 0, h)), 0.045, colour="rail", seg=6)
    b.rod(a + V((0, 0, h * 0.5)), c + V((0, 0, h * 0.5)), 0.03, colour="rail", seg=6)
    b.box((d.length, 0.04, 0.15), None, colour="wall_dark", panel=False, bevel=0,
          matrix=Matrix.Translation(a.lerp(c, 0.5) + V((0, 0, 0.08))) @ Matrix.Rotation(math.atan2(d.y, d.x), 4, "Z"))


def catwalk(b, p0, p1, width=2.2):
    a, c = V(p0), V(p1)
    d = c - a
    ang = math.atan2(d.y, d.x)
    side = V((-math.sin(ang), math.cos(ang), 0))
    rot = Matrix.Rotation(ang, 4, "Z")
    b.box((d.length, width, 0.12), None, colour="grate", panel=False, bevel=0.01,
          matrix=Matrix.Translation(a.lerp(c, 0.5)) @ rot)
    for s in (-1, 1):  # edge stringers
        b.box((d.length, 0.12, 0.3), None, colour="wall_dark", panel=False, bevel=0.02,
              matrix=Matrix.Translation(a.lerp(c, 0.5) + side * s * width / 2 + V((0, 0, -0.12))) @ rot)
    n = max(1, int(d.length / 4))
    for i in range(n + 1):  # cross members underneath
        p = a.lerp(c, i / n)
        b.box((0.15, width, 0.2), None, colour="wall_dark", panel=False, bevel=0.01,
              matrix=Matrix.Translation(p + V((0, 0, -0.2))) @ rot)


def stairs(b, bottom, top, width=1.6):
    a, c = V(bottom), V(top)
    d = c - a
    steps = max(3, int(d.z / 0.22))
    ang = math.atan2(d.y, d.x)
    rot = Matrix.Rotation(ang, 4, "Z")
    side = V((-math.sin(ang), math.cos(ang), 0))
    for i in range(steps):
        p = a.lerp(c, (i + 0.5) / steps)
        b.box((d.xy.length / steps * 1.1, width, 0.06), None, colour="grate", panel=False, bevel=0,
              matrix=Matrix.Translation(p) @ rot)
    for s in (-1, 1):
        off = side * s * (width / 2 + 0.05)
        b.beam(a + off + V((0, 0, -0.1)), c + off + V((0, 0, -0.1)), 0.08, 0.3, colour="wall_dark", panel=False)
        b.rod(a + off + V((0, 0, 1.0)), c + off + V((0, 0, 1.0)), 0.04, colour="rail", seg=6)
        for t in (0.0, 0.33, 0.66, 1.0):
            p = a.lerp(c, t) + off
            b.rod(p, p + V((0, 0, 1.0)), 0.035, colour="rail", seg=6)


def light_fixture(b, p, facing=V((0, 0, -1)), size=1.0):
    b.box((1.4 * size, 0.5 * size, 0.25 * size), None, colour="wall_dark", panel=False, bevel=0.03,
          matrix=Matrix.Translation(V(p)) @ kit.orient(V(facing), V((1, 0, 0))) @ kit.euler((90, 0, 0)))
    b.box((1.2 * size, 0.3 * size, 0.05 * size), None, colour="lamp", panel=False, bevel=0,
          matrix=Matrix.Translation(V(p) + V(facing).normalized() * 0.14 * size) @ kit.orient(V(facing), V((1, 0, 0)))
          @ kit.euler((90, 0, 0)))


# --------------------------------------------------------------------------
def build_floor():
    b = HBuilder("Hangar_Floor", detail_scale=2.0)
    tile = 8.0
    nx, ny = math.ceil(W / tile), math.ceil(D / tile)
    for ix in range(nx):
        for iy in range(ny):
            x = -HX + tile * (ix + 0.5)
            y = -HY + tile * (iy + 0.5)
            c = "concrete" if (ix + iy) % 2 == 0 else "concrete_dark"
            b.box((tile - 0.06, tile - 0.06, 0.4), (x, y, -0.2), colour=c, panel=False, bevel=0.02, greeble=False)
    # recessed wash pad with drainage grates
    b.box((34, 30, 0.08), (0, 0, 0.01), colour="concrete_dark", panel=False, bevel=0.02, greeble=False)
    for x in (-16.5, 16.5):
        b.box((0.9, 28, 0.05), (x, 0, 0.04), colour="grate", panel=False, bevel=0, greeble=False)
        for i in range(28):
            b.box((0.9, 0.06, 0.06), (x, -13.5 + i, 0.06), colour="wall_dark", panel=False, bevel=0, greeble=False)
    for y in (-14.5, 14.5):
        b.box((32, 0.9, 0.05), (0, y, 0.04), colour="grate", panel=False, bevel=0, greeble=False)
    # painted bay markings + hazard border
    for x in (-17.4, 17.4):
        b.box((0.3, 31, 0.02), (x, 0, 0.06), colour="paint_yellow", panel=False, bevel=0, greeble=False)
    for y in (-15.4, 15.4):
        b.box((35, 0.3, 0.02), (0, y, 0.06), colour="paint_yellow", panel=False, bevel=0, greeble=False)
    for i in range(18):
        b.box((1.2, 0.5, 0.02), (-17 + i * 2, -16.3, 0.06), rot=(0, 0, 35), colour="paint_yellow",
              panel=False, bevel=0, greeble=False)
    # central drain
    b.cyl(1.4, 0.06, (0, 0, 0.05), colour="grate", seg=24)
    for i in range(8):
        a = i * math.pi / 8
        b.box((2.7, 0.06, 0.07), None, colour="wall_dark", panel=False, bevel=0, greeble=False,
              matrix=Matrix.Translation(V((0, 0, 0.07))) @ Matrix.Rotation(a, 4, "Z"))
    return b.finish_env()


def build_walls():
    b = HBuilder("Hangar_Walls", detail_scale=2.0)
    bay = 8.0
    # side walls (x = +-HX) and front wall (y = -HY) : ribbed panels + buttress columns
    def wall_run(origin, along, inward, length, height):
        o, a, n = V(origin), V(along).normalized(), V(inward).normalized()
        rot = Matrix((a, n, V((0, 0, 1)))).transposed().to_4x4()
        bays = int(length / bay)
        for i in range(bays):
            c = o + a * (bay * (i + 0.5))
            for row, (z0, z1, col) in enumerate(((0, 3.5, "wall_dark"), (3.5, 12, "wall"), (12, height, "wall_light"))):
                hgt = z1 - z0
                b.box((bay - 0.15, 0.5, hgt - 0.15), None, colour=col, panel=True, bevel=0.05,
                      greeble=(row == 1 and i % 2 == 0),
                      matrix=Matrix.Translation(c + V((0, 0, z0 + hgt / 2))) @ rot)
            # horizontal ribs
            for z in (3.5, 8.0, 12.0, 18.0):
                b.box((bay, 0.35, 0.25), None, colour="wall_dark", panel=False, bevel=0.04,
                      matrix=Matrix.Translation(c + n * 0.35 + V((0, 0, z))) @ rot)
            # buttress column at bay edge
            e = o + a * (bay * i)
            b.box((1.2, 1.4, height), None, colour="wall_dark", panel=True, bevel=0.08, greeble=False,
                  matrix=Matrix.Translation(e + n * 0.6 + V((0, 0, height / 2))) @ rot)
            b.box((1.6, 1.8, 1.0), None, colour="wall", panel=False, bevel=0.08,
                  matrix=Matrix.Translation(e + n * 0.8 + V((0, 0, 0.5))) @ rot)
            light_fixture(b, e + n * 1.45 + V((0, 0, 10.5)), facing=n * 1 + V((0, 0, -0.6)), size=1.2)
        # pipe runs along the wall
        for z, r, colr in ((5.0, 0.32, "pipe"), (5.8, 0.22, "pipe_blue"), (6.4, 0.18, "pipe_green")):
            b.rod(o + n * 1.6 + V((0, 0, z)), o + a * length + n * 1.6 + V((0, 0, z)), r, colour=colr, seg=12)
            for i in range(bays + 1):
                p = o + a * (bay * i) + n * 1.6 + V((0, 0, z))
                b.cyl(r * 1.25, 0.25, None, colour="wall_dark", seg=12,
                      matrix=Matrix.Translation(p + a * 0.8) @ kit.orient(a))

    wall_run((-HX, HY, 0), (0, -1, 0), (1, 0, 0), D, H)    # left wall, back->front
    wall_run((HX, -HY, 0), (0, 1, 0), (-1, 0, 0), D, H)    # right wall
    wall_run((HX, -HY, 0), (-1, 0, 0), (0, 1, 0), W, H)    # front wall

    # ---- back wall (y = +HY): blast door, control rooms, catwalk, stairs
    bw_rot = Matrix(((1, 0, 0), (0, -1, 0), (0, 0, 1))).transposed().to_4x4()
    def back(x, z, w, h, depth=0.6, col="wall", y_off=0.0, **kw):
        b.box((w, depth, h), None, colour=col, matrix=Matrix.Translation(V((x, HY - depth / 2 - y_off, z))),
              **kw)

    door_w, door_h = 22.0, 16.0
    # wall blocks around the door
    side_w = (W - door_w) / 2
    for s in (-1, 1):
        cx = s * (door_w / 2 + side_w / 2)
        back(cx, 3.0, side_w, 6.0, col="wall_dark")
        back(cx, 6.0 + (H - 6.0) / 2, side_w, H - 6.0, col="wall")
    back(0, door_h + (H - door_h) / 2, door_w, H - door_h, col="wall_light")
    # door frame pillars + lintel
    for s in (-1, 1):
        back(s * (door_w / 2 + 1.0), door_h / 2 + 1, 2.2, door_h + 2, depth=2.0, col="wall_dark", y_off=0.0)
        b.hazard((s * (door_w / 2 + 1.0), HY - 2.05, 1.2), (0, 0, 0), 2.0, 1.4, blocks=6)
    back(0, door_h + 1.2, door_w + 4.4, 2.4, depth=2.2, col="wall_dark")
    # the door: two leaves with X-bracing
    for s in (-1, 1):
        cx = s * door_w / 4
        back(cx, door_h / 2, door_w / 2 - 0.15, door_h, depth=0.8, col="wall", y_off=0.9, greeble=False)
        y = HY - 1.75
        for (z0, z1) in ((0.6, door_h / 2), (door_h / 2, door_h - 0.6)):
            p0 = V((cx - door_w / 4 + 0.6, y, z0))
            p1 = V((cx + door_w / 4 - 0.6, y, z1))
            p2 = V((cx - door_w / 4 + 0.6, y, z1))
            p3 = V((cx + door_w / 4 - 0.6, y, z0))
            b.beam(p0, p1, 0.5, 0.25, colour="wall_light", up=V((0, -1, 0)), panel=False)
            b.beam(p2, p3, 0.5, 0.25, colour="wall_light", up=V((0, -1, 0)), panel=False)
            b.box((door_w / 2 - 0.6, 0.3, 0.5), (cx, y, z0), colour="wall_dark", panel=False)
        b.box((door_w / 2 - 0.6, 0.3, 0.5), (cx, y, door_h - 0.6), colour="wall_dark", panel=False)
        b.box((0.5, 0.3, door_h - 1.0), (cx - door_w / 4 + 0.6, y, door_h / 2), colour="wall_dark", panel=False)
        b.box((0.5, 0.3, door_h - 1.0), (cx + door_w / 4 - 0.6, y, door_h / 2), colour="wall_dark", panel=False)
    b.box((door_w - 1, 0.2, 0.25), (0, HY - 2.3, door_h - 0.2), colour="lamp", panel=False, bevel=0)
    # control rooms with lit windows, on both sides above the door
    for s in (-1, 1):
        cx = s * (door_w / 2 + 7.5)
        cz = 13.5
        b.box((10, 5, 5), (cx, HY - 2.5, cz), colour="wall", bevel=0.15)
        for i in range(3):
            wx = cx - 3.2 + i * 3.2
            b.box((2.6, 0.2, 2.0), (wx, HY - 5.05, cz + 0.4), colour="window", panel=False, bevel=0.02)
            b.box((2.8, 0.25, 0.15), (wx, HY - 5.1, cz - 0.65), colour="wall_dark", panel=False, bevel=0)
            b.box((0.12, 0.25, 2.2), (wx - 1.35, HY - 5.1, cz + 0.4), colour="wall_dark", panel=False, bevel=0)
        b.box((10.6, 5.6, 0.6), (cx, HY - 2.5, cz + 2.8), colour="wall_dark", panel=True, bevel=0.08)
        b.vent((cx + 3.5, HY - 5.1, cz + 2.1), (0, 0, 0), 1.6, 0.6, slats=4)
    # long catwalk across the back wall, with railing and stairs down on the right
    cw_z = 10.5
    catwalk(b, (-HX + 2, HY - 6.2, cw_z), (HX - 2, HY - 6.2, cw_z), width=2.4)
    railing(b, (-HX + 2, HY - 7.4, cw_z), (HX - 2, HY - 7.4, cw_z))
    for x in range(int(-HX + 6), int(HX - 2), 8):    # catwalk brackets
        b.beam((x, HY - 1.0, cw_z - 2.5), (x, HY - 6.2, cw_z - 0.2), 0.25, 0.4, colour="wall_dark", panel=False)
    stairs(b, (HX - 6, HY - 18, 0.0), (HX - 6, HY - 7.6, cw_z), width=1.8)
    catwalk(b, (HX - 6, HY - 7.6, cw_z), (HX - 6, HY - 6.2, cw_z), width=1.8)
    # side catwalks along both walls
    for s in (-1, 1):
        catwalk(b, (s * (HX - 2.2), HY - 6.2, cw_z), (s * (HX - 2.2), -HY + 4, cw_z), width=2.2)
        railing(b, (s * (HX - 3.4), HY - 7.4, cw_z), (s * (HX - 3.4), -HY + 4, cw_z))
    return b.finish_env()


def build_roof():
    b = HBuilder("Hangar_Roof", detail_scale=2.0)
    # arched roof made of panels between trusses
    segs = 12
    span = W
    rise = 6.0
    def arch(t):
        x = -span / 2 + span * t
        z = H + rise * math.sin(math.pi * t)
        return x, z
    for iy in range(int(D / 8)):
        y = -HY + 8 * (iy + 0.5)
        for i in range(segs):
            x0, z0 = arch(i / segs)
            x1, z1 = arch((i + 1) / segs)
            mid = V(((x0 + x1) / 2, y, (z0 + z1) / 2 + 0.2))
            ang = math.atan2(z1 - z0, x1 - x0)
            b.box((math.hypot(x1 - x0, z1 - z0) + 0.05, 7.9, 0.35), None, colour="wall_dark", panel=True,
                  bevel=0.04, greeble=False, matrix=Matrix.Translation(mid) @ Matrix.Rotation(-ang, 4, "Y"))
            if i in (3, 8) and iy % 2 == 0:   # skylight strips
                b.box((math.hypot(x1 - x0, z1 - z0) * 0.7, 5.0, 0.1), None, colour="window", panel=False, bevel=0,
                      matrix=Matrix.Translation(mid + V((0, 0, -0.2))) @ Matrix.Rotation(-ang, 4, "Y"))
    # gable end walls filling the arch above the front and back walls
    for y, inward in ((HY - 0.3, -1), (-HY + 0.3, 1)):
        for i in range(segs):
            x0, z0 = arch(i / segs)
            x1, z1 = arch((i + 1) / segs)
            top = max(z0, z1)
            hgt = top - H + 0.4
            b.box((x1 - x0 + 0.05, 0.6, hgt), ((x0 + x1) / 2, y, H + hgt / 2 - 0.2), colour="wall_dark",
                  panel=True, bevel=0.03, greeble=False)
            if i % 3 == 1:
                b.box((1.4, 0.2, 0.9), ((x0 + x1) / 2, y + inward * 0.35, H + 2.0), colour="window", panel=False, bevel=0)

    # trusses + gantry crane rails
    for iy in range(int(D / 8) + 1):
        y = -HY + 8 * iy
        b.beam((-HX, y, H), (HX, y, H), 0.5, 0.8, colour="wall", panel=False)
        pts = [V((*arch(i / segs)[:1], y, arch(i / segs)[1])) for i in range(segs + 1)]
        pts = [V((p.x, y, p.z - 0.3)) for p in pts]
        for i in range(segs):
            b.beam(pts[i], pts[i + 1], 0.45, 0.6, colour="wall", panel=False)
            bottom = V((pts[i].x, y, H))
            b.rod(bottom, pts[i], 0.12, colour="wall_dark", seg=6)
            b.rod(bottom, V((pts[i + 1].x, y, pts[i + 1].z)), 0.1, colour="wall_dark", seg=6)
        if iy % 2 == 1:
            for x in (-18, -6, 6, 18):
                light_fixture(b, (x, y, H - 0.6), size=1.6)
                b.rod(V((x, y, H - 0.4)), V((x, y, H)), 0.05, colour="rail", seg=6)
    for x in (-20, 20):
        b.beam((x, -HY, H - 1.4), (x, HY, H - 1.4), 0.9, 1.2, colour="paint_yellow", panel=False)
    b.beam((-20, 4, H - 2.4), (20, 4, H - 2.4), 1.2, 1.6, colour="paint_yellow", panel=False)  # crane bridge
    b.box((3, 3, 2.2), (4, 4, H - 3.8), colour="wall_dark")                                    # trolley
    b.rod(V((4, 4, H - 4.9)), V((4, 4, H - 12)), 0.06, colour="rail", seg=6)
    b.box((1.2, 1.2, 0.8), (4, 4, H - 12.4), colour="paint_yellow")
    return b.finish_env()


def build_props():
    b = HBuilder("Hangar_Props", detail_scale=1.2)
    # water reclamation plant (left back corner)
    for i, (x, y) in enumerate(((-HX + 6, HY - 14), (-HX + 6, HY - 22), (-HX + 13, HY - 18))):
        b.cyl(3.0, 9.0, (x, y, 4.5), colour="pipe_blue" if i < 2 else "wall_light", seg=24, rings=3)
        b.sphere(3.0, (x, y, 9.0), scale=(1, 1, 0.35), colour="wall_light", seg=24, rings=8)
        b.cyl(3.2, 0.6, (x, y, 0.3), colour="wall_dark", seg=24)
        b.box((1.2, 0.2, 0.6), (x, y - 3.05, 5.0), colour="screen", panel=False, bevel=0)
        for k in range(4):
            a = k * math.pi / 2
            b.rod(V((x + math.cos(a) * 3.0, y + math.sin(a) * 3.0, 0)),
                  V((x + math.cos(a) * 3.0, y + math.sin(a) * 3.0, 1.6)), 0.25, colour="wall_dark", seg=8)
    pts = [V((-HX + 9, HY - 14, 7)), V((-HX + 12, HY - 16, 7.5)), V((-HX + 13, HY - 18, 9.2))]
    b.tube(kit.catmull(pts, 6), 0.35, colour="pipe", seg=12)
    b.tube(kit.catmull([V((-HX + 13, HY - 21, 2)), V((-20, 0, 0.5)), V((-16.5, 0, 0.1))], 8), 0.3,
           colour="pipe_green", seg=12)
    # crates and barriers
    for (x, y, s) in ((HX - 8, -HY + 8, 2.2), (HX - 10.5, -HY + 8, 2.2), (HX - 9, -HY + 10.3, 2.0),
                      (HX - 9.2, -HY + 8.5, 1.5), (-HX + 9, -HY + 9, 2.4), (-HX + 9, -HY + 12, 2.4)):
        b.box((s, s, s), (x, y, s / 2), colour="olive", bevel=0.08, greeble=False)
        b.box((s * 1.02, s * 0.15, s * 1.02), (x, y, s / 2), colour="wall_dark", panel=False, bevel=0.02)
    for i in range(5):                                         # perforated low barriers
        x = -24 + i * 12
        b.box((5.0, 0.6, 1.4), (x, -HY + 20, 0.7), colour="wall_light", bevel=0.1, greeble=False)
        for k in range(6):
            b.cyl(0.12, 0.65, (x - 2 + k * 0.8, -HY + 20, 0.9), rot=(90, 0, 0), colour="grate", seg=8)
    # tool racks / consoles along the wash pad
    for s in (-1, 1):
        x = s * 20
        b.box((1.2, 3.0, 1.6), (x, -6, 0.8), colour="wall", bevel=0.06)
        b.box((0.1, 1.6, 0.9), (x - s * 0.62, -6, 1.3), colour="screen", panel=False, bevel=0)
        b.box((1.0, 6.0, 2.4), (x + s * 1.0, 6, 1.2), colour="wall_dark", bevel=0.06)
        for k in range(4):
            b.tube(kit.catmull([V((x + s * 0.4, 4 + k * 1.2, 2.0)), V((x - s * 0.4, 4 + k * 1.2, 1.0)),
                                V((x - s * 1.0, 4.4 + k * 1.2, 0.2))], 5), 0.06, colour="rubber", seg=6)
    return b.finish_env()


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
        add_leaf_bones=False, bake_anim=False)
    tris = sum(len(p.vertices) - 2 for p in obj.data.polygons)
    print(f"[EcoWash] exported {obj.name}: {tris} tris -> {path}")


def main():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    objs = [build_floor(), build_walls(), build_roof(), build_props()]
    for o in objs:
        export(o)
    bpy.ops.wm.save_as_mainfile(filepath=os.path.join(HERE, "Source", "hangar.blend"))


if __name__ == "__main__":
    main()
