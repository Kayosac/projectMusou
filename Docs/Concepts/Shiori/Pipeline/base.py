import bpy,numpy as np,pickle
def load():
    bpy.ops.wm.read_factory_settings(use_empty=True)
    bpy.ops.import_scene.fbx(filepath='__WORK__/raw/model.fbx')
    me=bpy.data.objects[0].data
    V=np.array([v.co[:] for v in me.vertices])
    uv=np.zeros(len(me.loops)*2);me.uv_layers[0].data.foreach_get('uv',uv);uv=uv.reshape(-1,2)
    F=[tuple(p.vertices) for p in me.polygons];UV=[uv[list(p.loop_indices)] for p in me.polygons]
    return V,F,UV,np.load('__WORK__/isl.npy'),np.load('__WORK__/cid.npy')
def fnormals(V,F):
    N=np.zeros((len(F),3))
    for i,f in enumerate(F):
        P=V[list(f)];Q=np.roll(P,-1,0);n=np.cross(P-P[0],Q-P[0]).sum(0);N[i]=n   # length = 2*area
    return N
def vnormals(V,F,FN=None):
    FN=fnormals(V,F) if FN is None else FN
    N=np.zeros_like(V)
    for i,f in enumerate(F):
        for v in f: N[v]+=FN[i]
    return N/np.maximum(np.linalg.norm(N,axis=1,keepdims=True),1e-15)
def subdiv(V,F,UV,N,tags=None,k=1.0):
    """one PN step: keeps every original vertex, bends new ones by the normals. quads -> 4 quads, tris -> 3 quads? no: 4 tris"""
    V=list(map(np.array,V));E={};nF=[];nU=[];src=[]
    def mid(a,b):
        key=(a,b) if a<b else (b,a)
        if key not in E:
            pa,pb=V[a],V[b];d=pb-pa
            m=(pa+pb)/2-k*((d@N[a])*N[a]*-1+(d@N[b])*N[b])*(-1)/8*1.0
            # cubic PN midpoint: (P1+3b210+3b120+P2)/8
            b1=(2*pa+pb-(d@N[a])*N[a])/3;b2=(2*pb+pa+(d@N[b])*N[b])/3
            m=(pa+3*b1+3*b2+pb)/8
            m=(1-k)*(pa+pb)/2+k*m
            E[key]=len(V);V.append(m)
        return E[key]
    for i,(f,u) in enumerate(zip(F,UV)):
        n=len(f);m=[mid(f[j],f[(j+1)%n]) for j in range(n)];um=[(u[j]+u[(j+1)%n])/2 for j in range(n)]
        if n==4:
            c=len(V);V.append(sum(V[x] for x in m)/2-sum(V[x] for x in f)/4);uc=u.mean(0)
            for j in range(4):
                nF.append((f[j],m[j],c,m[j-1]));nU.append(np.array([u[j],um[j],uc,um[j-1]]));src.append(i)
        else:
            for j in range(3):
                nF.append((f[j],m[j],m[j-1]));nU.append(np.array([u[j],um[j],um[j-1]]));src.append(i)
            nF.append(tuple(m));nU.append(np.array(um));src.append(i)
    return np.array(V),nF,nU,np.array(src)
def compact(V,F):
    u=sorted({v for f in F for v in f});mp={v:i for i,v in enumerate(u)}
    return V[u],[tuple(mp[v] for v in f) for f in F],np.array(u)
def weld(V,F,UV,eps=1e-5):
    from scipy.spatial import cKDTree
    t=cKDTree(V);r=np.arange(len(V))
    for a,b in sorted(map(tuple,t.query_pairs(eps))): r[b]=r[a] if r[a]<=a else r[a]
    for i in range(len(r)):
        while r[r[i]]!=r[i]: r[i]=r[r[i]]
    nF=[];nU=[];keep=[]
    for i,(f,u) in enumerate(zip(F,UV)):
        g=[r[v] for v in f];gg=[];uu=[]
        for j,v in enumerate(g):
            if v!=g[j-1]: gg.append(v);uu.append(u[j])
        if len(set(gg))>=3 and len(set(gg))==len(gg): nF.append(tuple(gg));nU.append(np.array(uu));keep.append(i)
    return nF,nU,np.array(keep)
def mkmesh(name,V,F,UV=None,mat=None,smooth=True):
    me=bpy.data.meshes.new(name);me.from_pydata([tuple(v) for v in V],[],[tuple(int(x) for x in f) for f in F]);me.update()
    if UV is not None:
        l=me.uv_layers.new(name='UVMap');l.data.foreach_set('uv',np.concatenate(UV).ravel())
    if smooth: me.polygons.foreach_set('use_smooth',[True]*len(me.polygons))
    o=bpy.data.objects.new(name,me);bpy.context.scene.collection.objects.link(o)
    if mat: me.materials.append(mat)
    return o
