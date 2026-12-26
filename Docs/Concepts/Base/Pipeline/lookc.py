import bpy, math
from mathutils import Vector
bpy.ops.wm.read_factory_settings(use_empty=True); sc = bpy.context.scene
T = {"HoloLight": (.95, .8, .6), "HoloMid": (.75, .38, .12), "HoloDark": (.28, .12, .05), "HoloInk": (.03, .015, .01), "HoloSpark": (1, .95, .8)}
for i, (n, turn) in enumerate((("Chibi_mechanic", .35), ("Chibi_mapper", -.3), ("Chibi_mechanic", 2.7), ("Chibi_mapper", 2.4))):
    with bpy.data.libraries.load(f"out/{n}.blend") as (a, b): b.objects = a.objects
    e = bpy.data.objects.new(n, None); sc.collection.objects.link(e); e.location = (i * .95 - 1.4, 0, 0); e.rotation_euler = (0, 0, turn)
    for o in b.objects:
        sc.collection.objects.link(o); o.hide_render = o.name.startswith("EyesShut")
        if o.parent is None: o.parent = e
for m in bpy.data.materials: m.use_nodes = True; p = m.node_tree.nodes["Principled BSDF"]; p.inputs["Base Color"].default_value = (*T[m.name.split(".")[0]], 1); p.inputs["Roughness"].default_value = .5
l = bpy.data.lights.new("a", "AREA"); l.size = 2; l.energy = 120; o = bpy.data.objects.new("a", l); sc.collection.objects.link(o); o.location = (1.5, -3, 3); o.rotation_euler = (Vector((0, 0, .5)) - o.location).to_track_quat("-Z", "Y").to_euler()
w = bpy.data.worlds.new("w"); sc.world = w; w.use_nodes = True; w.node_tree.nodes["Background"].inputs[0].default_value = (.12, .13, .15, 1)
c = bpy.data.cameras.new("c"); o = bpy.data.objects.new("c", c); sc.collection.objects.link(o); sc.camera = o; c.lens = 60; o.location = (0, -5.6, 3.0); o.rotation_euler = (Vector((0, 0, .48)) - o.location).to_track_quat("-Z", "Y").to_euler()
r = sc.render; r.engine = "CYCLES"; sc.cycles.samples = 16; sc.cycles.use_denoising = True; r.resolution_x, r.resolution_y = 1200, 480; r.filepath = "/tmp/c.jpg"; r.image_settings.file_format = "JPEG"; bpy.ops.render.render(write_still=True)
