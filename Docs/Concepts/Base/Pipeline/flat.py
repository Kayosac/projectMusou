# Чибики в FBX лежат плоским списком: при вложенности глубже одной ступени экспорт теряет поворот. Собирает их обратно BaseResident.
import bpy, sys
sys.path.insert(0, "/home/claude/base")
import solid
for n in ("Chibi_mechanic", "Chibi_mapper"):
    bpy.ops.wm.open_mainfile(filepath=f"/home/claude/base/out/{n}.blend")
    objs = [o for o in bpy.data.objects if o.type == "MESH"]
    held = {o: o.matrix_world.copy() for o in objs}
    for o in objs: o.parent = None
    for o in objs: o.matrix_world = held[o]
    bpy.context.view_layer.update()
    solid.export(f"/mnt/user-data/outputs/fix/{n}.fbx", objs)
