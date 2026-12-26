import bpy,bmesh,numpy as np,cv2,random
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath='raw/model.fbx')
me=bpy.data.objects[0].data
bm=bmesh.new();bm.from_mesh(me);uvl=bm.loops.layers.uv[0]
# islands
par=list(range(len(bm.faces)))
def f(a):
    while par[a]!=a: par[a]=par[par[a]];a=par[a]
    return a
for e in bm.edges:
    if len(e.link_loops)<2: continue
    L=e.link_loops
    for i in range(1,len(L)):
        a,b=L[0],L[i]
        ua={a.vert.index:a[uvl].uv,a.link_loop_next.vert.index:a.link_loop_next[uvl].uv}
        ub={b.vert.index:b[uvl].uv,b.link_loop_next.vert.index:b.link_loop_next[uvl].uv}
        if all((ua[k]-ub[k]).length<1e-5 for k in ua): par[f(a.face.index)]=f(b.face.index)
isl=np.array([f(i) for i in range(len(bm.faces))]);u,c=np.unique(isl,return_counts=True)
print('islands',len(u),sorted(c)[::-1][:40])
S=2048
im=cv2.resize(cv2.imread('raw/tex/base.jpg'),(S,S))
random.seed(1);
cov=np.zeros((S,S),np.uint16)
for fa in bm.faces:
    P=np.array([[l[uvl].uv.x*S,(1-l[uvl].uv.y)*S] for l in fa.loops])
    m=np.zeros((S,S),np.uint8) if False else None
    cv2.polylines(im,[P.astype(np.int32)],True,(0,255,255),1)
cv2.imwrite('out/uv.png',im)
print('sharp',sum(not e.smooth for e in bm.edges))
