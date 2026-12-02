"""Modular foosball goal: Goal_CornerL, Goal_Middle (tileable), Goal_CornerR.
Run: python3 build_goal.py  (needs bpy, Pillow). Outputs into ./goal_out
Units metres. Mouth faces Blender -Y (Unity -Z), net extends back along +Y.
Layout (Blender/Unity X): CornerL pivot at its joining edge, geometry on -X side.
Middle spans x 0..W from its pivot. CornerR pivot at joining edge, geometry on +X.
Place: CornerL at 0, Middles at 0, W, 2W ... (n-1)W, CornerR at n*W.
"""
import bpy, bmesh, math, os
from mathutils import Vector, Matrix
from PIL import Image, ImageDraw

OUT = os.path.abspath("goal_out"); os.makedirs(OUT, exist_ok=True)

W  = 0.10    # tile width
H  = 0.15    # goal height (figurine is ~0.13)
DT = 0.05    # net depth at the top
DB = 0.09    # net depth at the ground
T  = 0.012   # bar thickness
R  = T / 2
NET_SPAN = 0.05  # metres covered by one repeat of the net texture (W must be a multiple)
SEG = 8      # octagonal bars, chunky like the figurine

bpy.ops.wm.read_factory_settings(use_empty=True)
scene = bpy.context.scene

# ---------------- textures ----------------
FRAME_COL = (238, 234, 222)
frame_png = os.path.join(OUT, "Goal_Frame_BaseColor.png")
Image.new("RGB", (256, 256), FRAME_COL).save(frame_png)

net_png = os.path.join(OUT, "Goal_Net.png")
N = 512; cells = 2; step = N // cells; lw = 14
net = Image.new("RGBA", (N, N), (0, 0, 0, 0)); d = ImageDraw.Draw(net)
for k in range(cells):
    c = step // 2 + k * step  # lines at cell centres -> seamless wrap
    d.rectangle((c - lw // 2, 0, c + lw // 2 - 1, N), fill=(245, 243, 236, 255))
    d.rectangle((0, c - lw // 2, N, c + lw // 2 - 1), fill=(245, 243, 236, 255))
    for j in range(cells):  # darker knots where ropes cross
        y = step // 2 + j * step
        d.ellipse((c - lw, y - lw, c + lw, y + lw), fill=(220, 216, 205, 255))
net.save(net_png)

def make_mat(name, png, alpha=False):
    m = bpy.data.materials.new(name)
    nt = m.node_tree; bsdf = nt.nodes["Principled BSDF"]
    tex = nt.nodes.new("ShaderNodeTexImage"); tex.image = bpy.data.images.load(png)
    nt.links.new(tex.outputs["Color"], bsdf.inputs["Base Color"])
    bsdf.inputs["Roughness"].default_value = 0.6
    if alpha:
        nt.links.new(tex.outputs["Alpha"], bsdf.inputs["Alpha"])
    return m
MAT_FRAME = make_mat("GoalFrame", frame_png)
MAT_NET = make_mat("GoalNet", net_png, alpha=True)

# ---------------- geometry helpers (bmesh) ----------------
def add_bar(bm, a, b, caps=True, r=R):
    """Octagonal prism from a to b. Faces tagged material 0 (frame)."""
    a, b = Vector(a), Vector(b); axis = (b - a); L = axis.length
    rot = axis.normalized().to_track_quat("Z", "Y").to_matrix().to_4x4()
    mtx = Matrix.Translation((a + b) / 2) @ rot
    res = bmesh.ops.create_cone(bm, cap_ends=caps, cap_tris=False, segments=SEG,
                                radius1=r, radius2=r, depth=L, matrix=mtx)
    return res["verts"]

def add_joint(bm, p, r=R * 1.25):
    mtx = Matrix.Translation(Vector(p))
    bmesh.ops.create_uvsphere(bm, u_segments=SEG, v_segments=6, radius=r, matrix=mtx)

def add_net_quad(bm, pts, uv_fn):
    """Double-sided quad; uv_fn(vertex co) -> (u,v). Material 1 (net)."""
    uvl = bm.loops.layers.uv.verify()
    for flip in (False, True):
        vs = [bm.verts.new(p) for p in pts]
        order = list(reversed(vs)) if flip else vs
        f = bm.faces.new(order); f.material_index = 1; f.smooth = False
        for loop in f.loops:
            loop[uvl].uv = uv_fn(loop.vert.co)

def finish(name, bm, frame_uv="smart"):
    me = bpy.data.meshes.new(name); bm.to_mesh(me); bm.free()
    ob = bpy.data.objects.new(name, me); scene.collection.objects.link(ob)
    me.materials.append(MAT_FRAME); me.materials.append(MAT_NET)
    bpy.context.view_layer.objects.active = ob
    for o in scene.objects: o.select_set(o == ob)
    # unwrap frame faces only (net UVs already set)
    bpy.ops.object.mode_set(mode="EDIT")
    bm2 = bmesh.from_edit_mesh(me)
    for f in bm2.faces: f.select = (f.material_index == 0)
    bmesh.update_edit_mesh(me)
    if frame_uv == "smart":
        bpy.ops.uv.smart_project(angle_limit=math.radians(60), island_margin=0.02)
    bpy.ops.object.mode_set(mode="OBJECT")
    for p in me.polygons:
        if p.material_index == 0: p.use_smooth = True
    bpy.ops.object.shade_smooth_by_angle(angle=math.radians(50), keep_sharp_edges=True)
    return ob

net_top_uv  = lambda co: (co.x / NET_SPAN, co.y / NET_SPAN)
slope_len = math.hypot(DB - DT, H)
def net_back_uv(co):  # distance down the slanted back panel
    t = (H - co.z) / H
    return (co.x / NET_SPAN, (DT / NET_SPAN) + t * slope_len / NET_SPAN)
net_side_uv = lambda co: (co.y / NET_SPAN, co.z / NET_SPAN)

# ---------------- Middle (tileable) ----------------
def build_middle():
    bm = bmesh.new()
    # open-ended bars (no caps) so neighbouring tiles join seamlessly
    bars = [((0, 0, H), (W, 0, H)),        # crossbar
            ((0, DT, H), (W, DT, H)),      # rear top bar
            ((0, DB, R), (W, DB, R))]      # rear ground bar
    for a, b in bars: add_bar(bm, a, b, caps=False)
    add_net_quad(bm, [(0, 0, H), (W, 0, H), (W, DT, H), (0, DT, H)], net_top_uv)
    add_net_quad(bm, [(0, DT, H), (W, DT, H), (W, DB, 0), (0, DB, 0)], net_back_uv)
    ob = finish("Goal_Middle", bm, frame_uv="manual")
    # tileable frame UVs: U follows X (0..1 per tile), V goes around the bar
    me = ob.data; uvl = me.uv_layers.active.data
    centres = [(0, H), (DT, H), (DB, R)]
    for p in me.polygons:
        if p.material_index != 0: continue
        cy, cz = min(centres, key=lambda c: (p.center.y - c[0])**2 + (p.center.z - c[1])**2)
        band = centres.index((cy, cz))
        angs = []
        for li in p.loop_indices:
            co = me.vertices[me.loops[li].vertex_index].co
            angs.append(math.atan2(co.z - cz, co.y - cy))
        if max(angs) - min(angs) > math.pi:  # fix wrap seam
            angs = [a + 2 * math.pi if a < 0 else a for a in angs]
        for li, a in zip(p.loop_indices, angs):
            co = me.vertices[me.loops[li].vertex_index].co
            v = band / 3 + (a / (2 * math.pi) % 1.0001) * (1 / 3) * 0.95
            uvl[li].uv = (co.x / W, v)
    return ob

# ---------------- Corner (left; right is a mirror) ----------------
def build_corner(name, mirror=False):
    bm = bmesh.new()
    x = -R  # post centre so its inner face sits on the tile boundary (x=0)
    add_bar(bm, (x, 0, 0), (x, 0, H))                    # front post
    add_bar(bm, (x, 0, H), (0, 0, H), caps=False)        # crossbar stub to the joint
    add_bar(bm, (x, 0, H), (x, DT, H))                   # side top bar
    add_bar(bm, (x, DT, H), (x, DB, R))                  # slanted rear stanchion
    add_bar(bm, (x, 0, R), (x, DB, R))                   # side ground bar
    add_bar(bm, (x, DT, H), (0, DT, H), caps=False)      # rear top stub
    add_bar(bm, (x, DB, R), (0, DB, R), caps=False)      # rear ground stub
    for p in [(x, 0, H), (x, DT, H), (x, DB, R), (x, 0, R)]:
        add_joint(bm, p)
    # side net panel (trapezoid) in the post's centre plane
    add_net_quad(bm, [(x, 0, 0), (x, DB, 0), (x, DT, H), (x, 0, H)], net_side_uv)
    if mirror:
        bmesh.ops.scale(bm, vec=(-1, 1, 1), verts=bm.verts)
        bmesh.ops.reverse_faces(bm, faces=bm.faces)
    return finish(name, bm)

mid = build_middle()
cl = build_corner("Goal_CornerL")
cr = build_corner("Goal_CornerR", mirror=True)

def export(ob, fname):
    for o in scene.objects: o.select_set(o == ob)
    bpy.ops.export_scene.fbx(filepath=os.path.join(OUT, fname), use_selection=True,
        object_types={"MESH"}, apply_scale_options="FBX_SCALE_ALL", bake_space_transform=True,
        axis_forward="-Z", axis_up="Y", mesh_smooth_type="FACE",
        path_mode="COPY", embed_textures=True, add_leaf_bones=False)
    print(fname, "tris:", sum(len(p.vertices) - 2 for p in ob.data.polygons))
export(mid, "Goal_Middle.fbx"); export(cl, "Goal_CornerL.fbx"); export(cr, "Goal_CornerR.fbx")

# ---------------- preview: L + 3 middles + R, figurine for scale ----------------
n = 3
mid.location.x = 0
for i in range(1, n):
    c = mid.copy(); c.location.x = i * W; scene.collection.objects.link(c)
cr.location.x = n * W
fig_path = os.path.abspath("out/FoosballFigurine.fbx")
if os.path.exists(fig_path):
    bpy.ops.import_scene.fbx(filepath=fig_path)
    for o in bpy.context.selected_objects:
        o.location = (n * W / 2 + 0.06, -0.09, 0.096)
bpy.ops.mesh.primitive_plane_add(size=2, location=(0, 0, 0))
g = bpy.context.object; gm = bpy.data.materials.new("pitch")
gm.node_tree.nodes["Principled BSDF"].inputs["Base Color"].default_value = (0.05, 0.22, 0.12, 1)
g.data.materials.append(gm)

# preview-only: stop the coincident double-sided net shadowing itself in Cycles
nt = MAT_NET.node_tree; bsdf = nt.nodes["Principled BSDF"]; out = nt.nodes["Material Output"]
lp = nt.nodes.new("ShaderNodeLightPath"); tr = nt.nodes.new("ShaderNodeBsdfTransparent")
mix = nt.nodes.new("ShaderNodeMixShader")
nt.links.new(lp.outputs["Is Shadow Ray"], mix.inputs[0])
nt.links.new(bsdf.outputs[0], mix.inputs[1]); nt.links.new(tr.outputs[0], mix.inputs[2])
nt.links.new(mix.outputs[0], out.inputs["Surface"])
scene.render.engine = "CYCLES"; scene.cycles.device = "CPU"; scene.cycles.samples = 48
scene.render.resolution_x = 1400; scene.render.resolution_y = 800
world = bpy.data.worlds.new("w"); scene.world = world
world.node_tree.nodes["Background"].inputs[0].default_value = (0.55, 0.6, 0.6, 1)
world.node_tree.nodes["Background"].inputs[1].default_value = 0.7
bpy.ops.object.light_add(type="SUN", rotation=(math.radians(50), math.radians(10), math.radians(-30)))
bpy.context.object.data.energy = 3.5
bpy.ops.object.camera_add(); cam = bpy.context.object; scene.camera = cam; cam.data.lens = 50
tgt = Vector((n * W / 2, 0.03, 0.06))
for nm, pos in (("front", (n * W / 2 - 0.25, -0.55, 0.22)), ("back", (n * W / 2 + 0.3, 0.5, 0.25))):
    cam.location = pos
    cam.rotation_euler = (tgt - Vector(pos)).to_track_quat("-Z", "Y").to_euler()
    scene.render.filepath = os.path.join(OUT, f"preview_{nm}.png")
    bpy.ops.render.render(write_still=True)
