"""Примерка в Cycles: python look.py кадр.png [x y дистанция наклон]"""
import bpy, math, sys
from mathutils import Vector, Matrix
from mats import M
bpy.ops.wm.read_factory_settings(use_empty=True); sc = bpy.context.scene
def put(file, at=(0, 0, 0)):
    with bpy.data.libraries.load(f"out/{file}.blend") as (a, b): b.objects = a.objects
    e = bpy.data.objects.new(file, None); sc.collection.objects.link(e); e.location = at
    for o in b.objects:
        if o: sc.collection.objects.link(o); o.parent = e
put("Case"); put("Board_work1", (-.2, 0, 0)); put("Board_sealed", (-5.2, 0, 0))
WX = -.2
put("Module_mechanic", (WX + 2.05, .65, .02)); put("Module_drum", (WX - 2.05, .65, .02)); put("Module_chance", (WX - .2, -1.2, .02)); put("Module_mapper", (-2.6, -3.72, -.43)); put("Module_drum", (-1.2, -3.72, -.43)) if False else None
def lin(c): return [((v + .055) / 1.055) ** 2.4 if v > .04 else v / 12.92 for v in c]
for ma in bpy.data.materials:
    k = M.get(ma.name.split(".")[0])
    if not k: print("нет", ma.name); continue
    ma.use_nodes = True; t = ma.node_tree; p = next(n for n in t.nodes if n.type == "BSDF_PRINCIPLED"); L = t.links.new
    def img(f, data):
        n = t.nodes.new("ShaderNodeTexImage"); n.image = bpy.data.images.load(f"//out/{f}.png" if False else f"/home/claude/base/out/{f}.png", check_existing=True); n.image.colorspace_settings.name = "Non-Color" if data else "sRGB"; n.image.alpha_mode = "CHANNEL_PACKED"; return n
    p.inputs["Metallic"].default_value = k["metal"]; p.inputs["Roughness"].default_value = (1 - min(k["smooth"], 1)) ** 1
    if k["base"]:
        x = t.nodes.new("ShaderNodeMix"); x.data_type = "RGBA"; x.blend_type = "MULTIPLY"; x.inputs[0].default_value = 1; L(img(k["base"], False).outputs[0], x.inputs[6]); x.inputs[7].default_value = (*lin(k["color"]), 1); L(x.outputs[2], p.inputs["Base Color"])
        i = img(k["mask"], True); s = t.nodes.new("ShaderNodeSeparateColor"); L(i.outputs[0], s.inputs[0]); a = t.nodes.new("ShaderNodeMath"); a.operation = "MULTIPLY"; a.inputs[1].default_value = k["metal"]; L(s.outputs[0], a.inputs[0]); L(a.outputs[0], p.inputs["Metallic"])
        r = t.nodes.new("ShaderNodeMath"); r.operation = "MULTIPLY_ADD"; r.inputs[1].default_value = -k["smooth"]; r.inputs[2].default_value = 1; L(i.outputs[1], r.inputs[0]); L(r.outputs[0], p.inputs["Roughness"])
    else: p.inputs["Base Color"].default_value = (*lin(k["color"]), 1)
    if k["normal"]: n = t.nodes.new("ShaderNodeNormalMap"); L(img(k["normal"], True).outputs[0], n.inputs[1]); L(n.outputs[0], p.inputs["Normal"])
    if any(k["glow"]): p.inputs["Emission Color"].default_value = (*lin(k["glow"]), 1); p.inputs["Emission Strength"].default_value = {"Heart": 14, "Strip": 26, "Guide": 9, "Ember": 5}.get(ma.name.split(".")[0], 12)
def area(at, to, w, h, power, col):
    l = bpy.data.lights.new("a", "AREA"); l.shape = "RECTANGLE"; l.size, l.size_y, l.energy, l.color = w, h, power, col; o = bpy.data.objects.new("a", l); sc.collection.objects.link(o); o.location = at; o.rotation_euler = (Vector(to) - Vector(at)).to_track_quat("-Z", "Y").to_euler()
area((3, 7, 7), (0, 0, 0), 9, 1.2, 900, (.55, .75, 1)); area((-7, -3, 7), (0, 0, 0), 3, 3, 260, (1, .72, .5)); area((8, -1, 5), (1, 0, 0), .6, 6, 260, (.5, .9, .85))
w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (.012, .016, .022, 1)
a = [float(v) for v in sys.argv[2:]] or [-1.2, -1.0, 21, 58]
c = bpy.data.cameras.new("c"); c.angle_y = math.radians(24); c.sensor_fit = "VERTICAL"; c.angle = math.radians(24); o = bpy.data.objects.new("c", c); sc.collection.objects.link(o); sc.camera = o; t = math.radians(a[3]); o.location = (a[0], a[1] - a[2] * math.cos(t), a[2] * math.sin(t)); o.rotation_euler = (math.pi / 2 - t, 0, 0)
r = sc.render; r.engine = "CYCLES"; sc.cycles.samples = 40; sc.cycles.use_denoising = True; sc.cycles.max_bounces = 4; r.resolution_x, r.resolution_y = 1280, 720; r.filepath = sys.argv[1]; r.image_settings.file_format = "JPEG"; r.image_settings.quality = 92; sc.view_settings.view_transform = "AgX"; sc.view_settings.exposure = .3
bpy.ops.render.render(write_still=True)
