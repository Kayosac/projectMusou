"""Regenerate Exposed Seabed in Blender 5.3.
blender --background --factory-startup --python-exit-code 1 --python build.py
Requires the adjacent source modules and ../../ExposedSeabed-Wide-PBR.png.
"""
import os, sys, bpy
sys.dont_write_bytecode=True
here=os.path.dirname(os.path.realpath(__file__))
sys.path.insert(0,here)
import common, shore, weather, gear, skyline, ships
from mathutils import Vector

def camera_copy(cam, collection, name, location=None, focus=None, lens=None):
    c=cam.copy()
    c.name=name
    c.data=cam.data.copy();c.data.name=name
    collection.objects.link(c)
    if location is not None:
        c.location=location
        c.rotation_euler=(Vector(focus)-c.location).to_track_quat('-Z','Y').to_euler()
        c.data.lens=lens
    c.data.passepartout_alpha=1.
    return c

def render_setup(s):
    s.render.engine='CYCLES'
    s.cycles.samples=32
    s.cycles.use_denoising=True
    s.cycles.use_adaptive_sampling=True
    s.cycles.adaptive_threshold=.025
    s.cycles.preview_samples=16
    s.cycles.use_preview_denoising=True
    s.cycles.max_bounces=5
    s.cycles.diffuse_bounces=2
    s.cycles.glossy_bounces=3
    s.cycles.transmission_bounces=3
    s.cycles.sample_clamp_indirect=4.
    s.render.resolution_percentage=100
    s.render.image_settings.file_format='PNG'
    s.render.image_settings.color_mode='RGB'
    s.render.image_settings.color_depth='8'
    s.render.filepath='//renders/'
    s.unit_settings.system='METRIC'
    s.unit_settings.length_unit='METERS'

def frame_view(s):
    for scr in bpy.data.screens:
        for area in scr.areas:
            if area.type=='VIEW_3D':
                v=area.spaces.active
                v.clip_start=.1;v.clip_end=3000
                v.overlay.show_overlays=False
                v.shading.type='SOLID'
                v.shading.color_type='MATERIAL';v.shading.light='STUDIO'
                v.shading.show_cavity=True;v.shading.cavity_type='BOTH'
                v.shading.curvature_ridge_factor=1.14;v.shading.curvature_valley_factor=1.18
                v.shading.show_object_outline=False
                v.shading.background_type='VIEWPORT';v.shading.background_color=(.13,.153,.185)
                rv=v.region_3d;rv.view_perspective='CAMERA'
                rv.view_distance=53;rv.view_rotation=s.camera.rotation_euler.to_quaternion()
                rv.view_location=s.camera.location+(rv.view_rotation@Vector((0,0,-53)))
                rv.view_camera_zoom=11.8
                if scr.name.startswith('Layout'):v.camera=s.camera

def notes():
    txt=bpy.data.texts.new('Сцена • Базальтовый берег')
    txt.write("""ОБНАЖИВШЕЕСЯ ДНО  /  БАЗАЛЬТОВЫЙ БЕРЕГ

01  •  Camera match
Кадр по ExposedSeabed-Wide-PBR.png. F12 запускает рендер в Cycles.
На видимые из исходной камеры поверхности проецируется цвет концепта.
Второе упакованное изображение хранит расстояние до ближайших поверхностей.
Иллюстрация задаёт значительную часть цвета и мелких деталей этого кадра.

02  •  PBR
Те же объекты, свет и процедурные материалы, без проекции. В этом режиме
удобно менять освещение, геометрию и смотреть на берег с других точек.
Вторая камера «Deckside» даёт ракурс из района снастей. Выберите её
в свойствах сцены или выделите в Outliner и нажмите Ctrl + Num 0.

По умолчанию для быстрого осмотра открывается Solid с цветами материалов.
Z → Rendered показывает освещение. Num 0 переключает вид камеры.
Переключатель сцен находится вверху справа. Геометрия общая для двух сцен.
Камеры у них разные. При перемещении исходной камеры проекция затухает.

Видимые размеры и взаимное положение объектов выверены по одному ракурсу.
Глубина, обратные стороны, берег вне кадра и абсолютный масштаб оценочные.
Исходный ракурс рассчитан для 1672 × 941. Уровень воды находится у Z = 0.
Это статичная локация. Вода, туман и свет настроены для рендера в Cycles.
""")

def build():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    prefs=bpy.context.preferences.filepaths;prefs.save_version=0
    s=bpy.context.scene
    s.name='01  •  Camera match'
    s.view_layers[0].name='Exposed Seabed'
    render_setup(s)
    cam=common.camera()
    cam.name='01   /   Survey camera   •   1672 × 941'
    cam.data.passepartout_alpha=1.
    weather.sky()
    shore.shingle()
    edges=shore.terraces()
    weather.falls()
    shore.shorelife(edges)
    skyline.build();ships.build();gear.build()
    bpy.context.view_layer.update()
    for ob in s.objects:
        if ob.type!='MESH':continue
        if ob.data.validate(verbose=False):print('Repaired',ob.name)
        ob.data.update()
    for c in s.collection.children:
        c.color_tag='COLOR_'+{'0':'05','1':'04','2':'08','3':'06','T':'02','S':'07','F':'03'}.get(c.name[0],'01')
    weather.air(cam,True)
    render_setup(s)
    s['project_concept']=1.
    s.id_properties_ui('project_concept').update(min=0.,max=1.,description='Weight of projected concept colour in the registered camera')
    s.view_settings.view_transform='Standard'
    s.view_settings.look='None'
    s.view_settings.exposure=0
    s.cycles.samples=12
    s.cycles.use_denoising=False
    s.render.filter_size=.86
    s.cycles.sample_clamp_direct=6.
    s.render.filepath='//renders/Match-'
    p=s.copy();p.name='02  •  PBR';p.use_fake_user=True
    p['project_concept']=0.
    p.view_settings.view_transform='AgX'
    p.view_settings.look='AgX - Medium High Contrast'
    p.view_settings.exposure=-.245
    p.render.filter_size=1.25
    p.cycles.samples=40
    p.cycles.use_denoising=True
    p.cycles.sample_clamp_direct=16.
    p.render.filepath='//renders/PBR-'
    p.collection.children.unlink(cam.users_collection[0])
    cc=bpy.data.collections.new('00   •   Camera   /   PBR');cc.color_tag='COLOR_05'
    p.collection.children.link(cc)
    p.camera=camera_copy(cam,cc,'02   /   Wide   •   PBR')
    side=camera_copy(cam,cc,'03   /   Deckside   •   PBR',(8.42,21.35,5.87),(4.2,51.4,4.4),25.8)
    for im in bpy.data.images:
        if im.packed_file:im.filepath='//'+os.path.basename(im.filepath)
    bpy.context.window.scene=s
    bpy.context.view_layer.update()
    frame_view(s);notes()
    assert len([i for i in bpy.data.images if i.packed_file])==2
    assert cam in s.objects[:] and p.camera in p.objects[:]
    path=os.path.join(os.path.dirname(here),'ExposedSeabed.blend')
    print('Saving',path, len(s.objects), 'objects,',sum(len(m.polygons) for m in bpy.data.meshes),'polygons')
    bpy.ops.wm.save_as_mainfile(filepath=path,compress=True,relative_remap=False)
if __name__=='__main__':build()
