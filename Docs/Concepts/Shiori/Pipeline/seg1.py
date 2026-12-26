import bpy,bmesh,numpy as np,cv2
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath='raw/model.fbx')
me=bpy.data.objects[0].data
bm=bmesh.new();bm.from_mesh(me);uvl=bm.loops.layers.uv[0];bm.faces.ensure_lookup_table()
par=list(range(len(bm.faces)))
def f(a):
    while par[a]!=a: par[a]=par[par[a]];a=par[a]
    return a
for e in bm.edges:
    L=e.link_loops
    for i in range(1,len(L)):
        a,b=L[0],L[i]
        ua={a.vert.index:a[uvl].uv,a.link_loop_next.vert.index:a.link_loop_next[uvl].uv}
        ub={b.vert.index:b[uvl].uv,b.link_loop_next.vert.index:b.link_loop_next[uvl].uv}
        if all((ua[k]-ub[k]).length<1e-5 for k in ua): par[f(a.face.index)]=f(b.face.index)
r=np.array([f(i) for i in range(len(bm.faces))]);u,inv=np.unique(r,return_inverse=True)
np.save('isl.npy',inv)
# face colour: median of samples
tex=cv2.cvtColor(cv2.imread('up_base.png'),cv2.COLOR_BGR2RGB)
col=np.zeros((len(bm.faces),3));sd=np.zeros(len(bm.faces))
rng=np.random.default_rng(0)
for fa in bm.faces:
    U=np.array([l[uvl].uv[:] for l in fa.loops]);w=rng.dirichlet(np.ones(len(U))*1.5,60);p=w@U
    c=tex[np.clip(((1-p[:,1])*4096).astype(int),0,4095),np.clip((p[:,0]*4096).astype(int),0,4095)]
    col[fa.index]=np.median(c,0);sd[fa.index]=c.std(0).mean()
np.save('fcol.npy',col)
cid=np.load('cid.npy');cen=np.array([fa.calc_center_median()[:] for fa in bm.faces]);np.save('fcen.npy',cen)
for i in range(len(u)):
    m=inv==i
    print(i,m.sum(),'comp',np.unique(cid[m]),'c',col[m].mean(0).round().astype(int),'sd',col[m].std(0).mean().round(),'lo',cen[m].min(0).round(3),'hi',cen[m].max(0).round(3))
