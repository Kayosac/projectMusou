import bpy,bmesh,numpy as np,collections
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath='raw/model.fbx')
for o in bpy.data.objects:
    print(o.name,o.type,o.matrix_world,o.dimensions, o.parent)
    if o.type=='MESH':
        me=o.data
        print(len(me.vertices),len(me.polygons),collections.Counter(len(p.vertices) for p in me.polygons),[u.name for u in me.uv_layers],[m.name for m in me.materials], me.has_custom_normals, o.data.shape_keys)
        bm=bmesh.new();bm.from_mesh(me)
        def comps(bm):
            seen=set();out=[]
            for v in bm.verts:
                if v.index in seen: continue
                st=[v];seen.add(v.index);c=[]
                while st:
                    x=st.pop();c.append(x)
                    for e in x.link_edges:
                        y=e.other_vert(x)
                        if y.index not in seen: seen.add(y.index);st.append(y)
                out.append(c)
            return out
        print('raw comps',len(comps(bm)),'bnd',sum(e.is_boundary for e in bm.edges),'nonman',sum(len(e.link_faces)>2 for e in bm.edges),'loose',sum(not v.link_faces for v in bm.verts))
        bmesh.ops.remove_doubles(bm,verts=bm.verts,dist=1e-6)
        bm.verts.index_update();bm.verts.ensure_lookup_table()
        cs=sorted(comps(bm),key=lambda c:-len(c))
        print('welded',len(bm.verts),len(bm.faces),'comps',len(cs),'bnd',sum(e.is_boundary for e in bm.edges),'nonman',sum(len(e.link_faces)>2 for e in bm.edges),'degenerate',sum(f.calc_area()<1e-10 for f in bm.faces))
        for c in cs[:60]:
            P=np.array([v.co for v in c]); print(len(c),P.min(0).round(3),P.max(0).round(3), 'bnd',sum(e.is_boundary for v in c for e in v.link_edges)//2)
        for m in me.materials:
            for n in m.node_tree.nodes: print(n.type,n.name,getattr(n,'image',None) and n.image.filepath)
