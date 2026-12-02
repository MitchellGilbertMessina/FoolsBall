"""Cartoon foosball player (FOZBALL promo style).
Run: python3 build_cartoon.py   (needs bpy, Pillow). Outputs into ./cartoon_out
Built in cm, exported in metres (~13 cm tall). Faces Blender -Y (Unity -Z).
Pivot sits on the rod axis (through the shoulders), rod runs along X.
"""
import bpy, bmesh, math, os
from mathutils import Vector, Matrix
from PIL import Image, ImageDraw

OUT = os.path.abspath("cartoon_v3_out"); os.makedirs(OUT, exist_ok=True)
TEX = 1024
ROD_Z = 7.0  # cm

TEAMS = {
    "Blue": {"Skin": (150, 100, 72), "Hair": (78, 52, 36), "Shirt": (74, 128, 204),
             "Stripe": (110, 168, 240), "Base": (56, 104, 178), "BaseStripe": (110, 168, 240)},
    "Red":  {"Skin": (236, 196, 160), "Hair": (90, 62, 44), "Shirt": (238, 70, 20),
             "Stripe": (196, 52, 18), "Base": (200, 56, 18), "BaseStripe": (196, 52, 18)},
}
SLOTS = ["Skin", "Hair", "Shirt", "Stripe", "Base", "BaseStripe"]
SL = {n: i for i, n in enumerate(SLOTS)}

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene
bm = bmesh.new()
PART = bm.faces.layers.int.new("part")
FEET, BODY, HEAD = 1, 2, 3
def tag(pid):
    for f in bm.faces:
        if f[PART] == 0: f[PART] = pid

def lathe(profile, segs=24, rib_amp=0.0, rib_count=12, y_scale=0.85, slot_fn=None):
    """Revolve (z, r) profile around Z. Ribs = radial cos ripple; amp fades per ring via profile[i][2]."""
    rings = []
    for z, r, ramp in profile:
        ring = []
        for j in range(segs):
            a = 2 * math.pi * j / segs
            rr = r * (1 - rib_amp * ramp * 0.5 * (1 - math.cos(rib_count * a)))
            ring.append(bm.verts.new((rr * math.sin(a), -rr * math.cos(a) * y_scale, z)))
        rings.append(ring)
    for k in range(len(rings) - 1):
        for j in range(segs):
            f = bm.faces.new((rings[k][j], rings[k][(j + 1) % segs],
                              rings[k + 1][(j + 1) % segs], rings[k + 1][j]))
            f.material_index = slot_fn(j) if slot_fn else 0
    for ring, z, flip in ((rings[0], profile[0][0], True), (rings[-1], profile[-1][0], False)):
        c = bm.verts.new((0, 0, z))
        for j in range(segs):
            vs = (ring[j], ring[(j + 1) % segs], c)
            f = bm.faces.new(vs[::-1] if flip else vs)
            f.material_index = slot_fn(j) if slot_fn else 0

def rounded_box(size, loc, bevel, segs, slot_fn):
    tmp = bmesh.new()
    bmesh.ops.create_cube(tmp, size=1)
    bmesh.ops.scale(tmp, vec=size, verts=tmp.verts)
    bmesh.ops.bevel(tmp, geom=tmp.edges[:] + tmp.verts[:], offset=bevel, segments=segs,
                    affect="EDGES", profile=0.5)
    bmesh.ops.translate(tmp, vec=loc, verts=tmp.verts)
    me = bpy.data.meshes.new("tmp"); tmp.to_mesh(me); tmp.free()
    for p in me.polygons: p.material_index = slot_fn(p.center)
    bm.from_mesh(me); bpy.data.meshes.remove(me)

# All dims in cm, rod axis at z=0. Spec: above rod <= 3.2, below 6.0-6.5, depth <= 2.7.
DEPTH = 2.7
# --- wide rounded base (the boots block): bottom at -6.25
rounded_box((3.6, 2.6, 1.5), (0, -0.05, -5.5), 0.65, 3, lambda c: SL["Base"]); tag(FEET)
# --- stubby blended legs, stretched
rounded_box((1.7, 1.2, 1.7), (0, 0, -4.6), 0.35, 2, lambda c: SL["Skin"])
# --- puffy ribbed jersey, elongated; oval cross-section to stay 2.7 deep
TR = 1.92
torso = [(-3.8, 1.35, 0), (-3.68, 1.7, 0.6), (-3.35, 1.88, 1), (-2.0, TR, 1), (-0.7, 1.88, 1),
         (0.0, 1.72, 0.9), (0.4, 1.4, 0.6), (0.62, 0.95, 0.3), (0.75, 0.5, 0)]
lathe(torso, segs=48, rib_amp=0.09, rib_count=12, y_scale=(DEPTH / 2) / TR,
      slot_fn=lambda j: SL["Stripe"] if ((j + 2) // 4) % 2 else SL["Shirt"])
# --- neck
lathe([(0.4, 0.5, 0), (0.9, 0.5, 0)], segs=12, y_scale=1, slot_fn=lambda j: SL["Skin"]); tag(BODY)
# --- big round head (big relative to the body), top at +3.15
HC = Vector((0, 0, 1.65)); HR = (1.6, DEPTH / 2, 1.5)
tmp = bmesh.new()
bmesh.ops.create_uvsphere(tmp, u_segments=20, v_segments=14, radius=1)
bmesh.ops.scale(tmp, vec=HR, verts=tmp.verts)
n = Vector((0, 0.38, 1)).normalized(); p0 = Vector((0, 0, 0.2 * HR[2]))
geom = tmp.verts[:] + tmp.edges[:] + tmp.faces[:]
bmesh.ops.bisect_plane(tmp, geom=geom, plane_co=p0, plane_no=n)
bmesh.ops.remove_doubles(tmp, verts=tmp.verts, dist=1e-5)
for f in tmp.faces:
    f.material_index = SL["Hair"] if (f.calc_center_median() - p0).dot(n) > 0 else SL["Skin"]
bmesh.ops.translate(tmp, vec=HC, verts=tmp.verts)
me = bpy.data.meshes.new("tmp"); tmp.to_mesh(me); tmp.free(); bm.from_mesh(me); bpy.data.meshes.remove(me)
tag(HEAD)
# --- to object: pivot on rod axis, cm -> m
bmesh.ops.rotate(bm, cent=(0, 0, 0), matrix=Matrix.Rotation(math.pi, 3, "Z"), verts=bm.verts)
xs, ys, zs = ([v.co[i] for v in bm.verts] for i in range(3))
print(f"BOUNDS cm: above rod {max(zs):.2f}, below rod {-min(zs):.2f}, width {max(xs)-min(xs):.2f}, depth {max(ys)-min(ys):.2f} (y {min(ys):.2f}..{max(ys):.2f})")
bmesh.ops.scale(bm, vec=(0.01, 0.01, 0.01), verts=bm.verts)
bmesh.ops.remove_doubles(bm, verts=bm.verts, dist=1e-5)
bmesh.ops.recalc_face_normals(bm, faces=bm.faces)
me = bpy.data.meshes.new("FozballPlayer"); bm.to_mesh(me); bm.free()
ob = bpy.data.objects.new("FozballPlayer", me); scene.collection.objects.link(ob)
bpy.context.view_layer.objects.active = ob; ob.select_set(True)
bpy.ops.object.mode_set(mode="EDIT"); bpy.ops.mesh.select_all(action="SELECT")
bpy.ops.uv.smart_project(angle_limit=math.radians(66), island_margin=0.012, scale_to_bounds=True)
bpy.ops.object.mode_set(mode="OBJECT")
bpy.ops.object.shade_smooth_by_angle(angle=math.radians(80))
print("tris:", sum(len(p.vertices) - 2 for p in me.polygons))

# --- colour templates per team, rasterised from UVs
uvl = me.uv_layers.active.data
def px(uv): return (uv[0] * TEX, (1 - uv[1]) * TEX)
def dilate(im, iters=16):
    """Push island colours outward into empty texels so filtering/mips never pick up background."""
    import numpy as np
    a = np.array(im).astype(np.int32); filled = a[..., 3] > 0
    for _ in range(iters):
        for dy, dx in ((0, 1), (0, -1), (1, 0), (-1, 0)):
            src = np.roll(np.roll(a, dy, 0), dx, 1); sf = np.roll(np.roll(filled, dy, 0), dx, 1)
            take = (~filled) & sf
            a[take] = src[take]; filled = filled | take
    return Image.fromarray(a.astype(np.uint8), "RGBA")

def template(pal, path, wire=False):
    im = Image.new("RGBA", (TEX, TEX), (0, 0, 0, 0)); d = ImageDraw.Draw(im)
    for p in me.polygons:
        pts = [px(uvl[li].uv) for li in p.loop_indices]
        col = (*pal[SLOTS[p.material_index]], 255)
        d.polygon(pts, fill=col, outline=col)
    im = dilate(im)
    bg = Image.new("RGBA", (TEX, TEX), (*pal["Shirt"], 255)); im = Image.alpha_composite(bg, im)
    if wire:
        d = ImageDraw.Draw(im)
        for p in me.polygons:
            d.polygon([px(uvl[li].uv) for li in p.loop_indices], outline=(0, 0, 0, 255), width=1)
    im.convert("RGB").save(path)
paths = {}
for team, pal in TEAMS.items():
    paths[team] = os.path.join(OUT, f"Player_{team}_BaseColor.png"); template(pal, paths[team])
template(TEAMS["Blue"], os.path.join(OUT, "Player_UVLayout_reference.png"), wire=True)

def tex_mat(name, png):
    m = bpy.data.materials.new(name); nt = m.node_tree; b = nt.nodes["Principled BSDF"]
    t = nt.nodes.new("ShaderNodeTexImage"); t.image = bpy.data.images.load(png)
    nt.links.new(t.outputs["Color"], b.inputs["Base Color"]); b.inputs["Roughness"].default_value = 0.5
    return m
mat_blue, mat_red = tex_mat("Player", paths["Blue"]), tex_mat("PlayerRed", paths["Red"])
me.materials.append(mat_blue)
for p in me.polygons: p.material_index = 0

# --- split into parts with pivots at their joints (metres, Blender z-up)
HEAD_PIVOT = Vector((0, 0, 0.0015))    # bottom of the head, sits in the neck
FEET_PIVOT = Vector((0, 0, -0.0545))   # bottom of the legs, buried inside the feet
parts = {}
for pid, name, pivot in ((HEAD, "Head", HEAD_PIVOT), (FEET, "Feet", FEET_PIVOT)):
    for o in scene.objects: o.select_set(o == ob)
    bpy.context.view_layer.objects.active = ob
    bpy.ops.object.mode_set(mode="EDIT")
    b = bmesh.from_edit_mesh(ob.data); lay = b.faces.layers.int.get("part")
    for f in b.faces: f.select = (f[lay] == pid)
    bmesh.update_edit_mesh(ob.data)
    bpy.ops.mesh.separate(type="SELECTED")
    bpy.ops.object.mode_set(mode="OBJECT")
    new = [o for o in bpy.context.selected_objects if o != ob][0]
    new.name = name; new.data.name = name
    new.data.transform(Matrix.Translation(-pivot)); new.location = pivot
    parts[name] = new
ob.name = "Body"; ob.data.name = "Body"; parts["Body"] = ob
root = bpy.data.objects.new("FozballPlayer", None); scene.collection.objects.link(root)
for o in parts.values():
    o.parent = root
    if "part" in o.data.attributes: o.data.attributes.remove(o.data.attributes["part"])
for o in scene.objects: o.select_set(o == root or o.parent == root)
bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, "FozballPlayer_v3.fbx"), use_selection=True,
    object_types={"EMPTY", "MESH"}, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
    axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE",
    path_mode="COPY", embed_textures=True, add_leaf_bones=False)
for n_, o in parts.items():
    print(n_, "tris:", sum(len(p.vertices) - 2 for p in o.data.polygons), "pivot:", tuple(round(v, 4) for v in o.location))

# --- previews: rigs driven the same way as the Unity script
for o in list(parts.values()) + [root]: o.hide_render = True
def rig(x, body=(1, 1, 1), head=(1, 1, 1), feet=(1, 1, 1), mat=None):
    r = bpy.data.objects.new("rig", None); scene.collection.objects.link(r); r.location.x = x
    for name, sc in (("Body", body), ("Head", head), ("Feet", feet)):
        c = parts[name].copy()
        if mat: c.data = c.data.copy(); c.data.materials[0] = mat
        scene.collection.objects.link(c); c.parent = r; c.hide_render = False
        c.scale = sc  # Blender (x width, y depth, z height)
    kids = {c.name.split(".")[0]: c for c in r.children}
    kids["Head"].location = (0, 0, HEAD_PIVOT.z * body[2])
    kids["Feet"].location = (0, 0, FEET_PIVOT.z * body[2])
    return r

scene.render.engine = "CYCLES"; scene.cycles.device = "CPU"; scene.cycles.samples = 48
world = bpy.data.worlds.new("w"); scene.world = world
world.node_tree.nodes["Background"].inputs[0].default_value = (0.75, 0.8, 0.75, 1)
world.node_tree.nodes["Background"].inputs[1].default_value = 0.45
bpy.ops.object.light_add(type="AREA", location=(0.3, 0.4, 0.35)); L = bpy.context.object
L.data.energy = 7; L.data.size = 0.5
L.rotation_euler = (Vector((0, 0, 0)) - L.location).to_track_quat("-Z", "Y").to_euler()
bpy.ops.object.camera_add(); cam = bpy.context.object; scene.camera = cam; cam.data.lens = 85
def shoot(name, pos, tgt, rx, ry):
    scene.render.resolution_x, scene.render.resolution_y = rx, ry
    cam.location = pos; cam.rotation_euler = (Vector(tgt) - Vector(pos)).to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = os.path.join(OUT, f"preview_{name}.png"); bpy.ops.render.render(write_still=True)
rig(-0.06)
rig(0.0, body=(0.85, 1, 0.9), head=(1.35, 1.1, 1.35), feet=(0.9, 1, 0.9), mat=mat_red)
rig(0.06, body=(1.3, 1, 1.05), head=(0.9, 1, 0.9), feet=(1.35, 1.05, 1.2))
shoot("variants", (0, 0.62, 0.0), (0, 0, -0.012), 1200, 700)
