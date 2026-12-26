import sys;sys.path.insert(0,'__WORK__')
from base import *;import numpy as np,pickle
H=pickle.load(open('head4.pkl','rb'));n,V,F,_=H['parts'][0];z=np.array(H['Gz']);tag=H['tag']
bpy.ops.wm.read_factory_settings(use_empty=True)
o=mkmesh('s',V,F);me=o.data;bpy.context.view_layer.objects.active=o;o.select_set(True)
_C=np.array([V[list(f)].mean(0) for f in F]);_N=fnormals(V,F);_N/=np.linalg.norm(_N,axis=1,keepdims=True)
_s=(z==104);z[_s&(((_N[:,2]<-.45)&(_C[:,2]<.850))|((_C[:,1]>-.0470)&(_C[:,2]<.8655)&(_N[:,1]>-.2)))]=99;z[z==104]=23
for _ in range(3):                                      # tidy border between the cheeks and the neck
    from collections import defaultdict as _dd
    _e=_dd(list)
    for i,f in enumerate(F):
        for a,b in zip(f,f[1:]+f[:1]): _e[(min(a,b),max(a,b))].append(i)
    _nb=_dd(list)
    for l in _e.values():
        if len(l)==2: _nb[l[0]].append(l[1]);_nb[l[1]].append(l[0])
    _z=z.copy()
    for i in range(len(F)):
        if _s[i] and _nb[i]:
            k=np.mean([z[j]==99 for j in _nb[i]])
            if z[i]==23 and k>.6: _z[i]=99
            elif z[i]==99 and k<.4: _z[i]=23
    z=_z
ear=np.isin(z,[103,105]);np.save('gz.npy',z)
from collections import defaultdict
ed=defaultdict(list)
for i,f in enumerate(F):
    for a,b in zip(f,f[1:]+f[:1]): ed[(min(a,b),max(a,b))].append(i)
seam=set()
for (a,b),l in ed.items():
    if len(l)==2 and ear[l[0]]!=ear[l[1]]: seam.add((a,b))
    if len(l)==2 and z[l[0]]!=z[l[1]] and {z[l[0]],z[l[1]]}=={103,105}: seam.add((a,b))        # ear front / back
    if abs(V[a][0])<1e-6 and abs(V[b][0])<1e-6 and (V[a][1]+V[b][1])/2>-.022 and len(l)==2 and z[l[0]]==99: seam.add((a,b))
    # under the chin: neck comes off
    if len(l)==2 and {z[l[0]],z[l[1]]}=={23,99}: seam.add((a,b))
for e in me.edges:
    k=(min(e.vertices),max(e.vertices))
    if k in seam: e.use_seam=True
bpy.ops.object.mode_set(mode='EDIT');bpy.ops.mesh.select_all(action='SELECT')
bpy.ops.uv.unwrap(method='ANGLE_BASED',margin=0.0);bpy.ops.object.mode_set(mode='OBJECT')
me=o.data;uv=np.zeros(len(me.loops)*2);me.uv_layers[0].data.foreach_get('uv',uv);uv=uv.reshape(-1,2)
U=[uv[list(p.loop_indices)] for p in me.polygons]
# islands
par=list(range(len(F)))
def fd(a):
    while par[a]!=a: par[a]=par[par[a]];a=par[a]
    return a
for k,l in ed.items():
    if len(l)==2 and k not in seam: par[fd(l[0])]=fd(l[1])
r=np.array([fd(i) for i in range(len(F))]);us,inv,c=np.unique(r,return_inverse=True,return_counts=True)
C=np.array([V[list(f)].mean(0) for f in F]);FN=fnormals(V,F)
big=[k for k in np.argsort(-c)]
info=[]
for k in big:
    q=np.where(inv==k)[0];A3=np.linalg.norm(FN[q],axis=1).sum()/2
    pts=np.vstack([U[i] for i in q]);a2=0
    for i in q:
        P=U[i];x,y=P[:,0],P[:,1];a2+=abs(np.dot(x,np.roll(y,-1))-np.dot(y,np.roll(x,-1)))/2
    s=np.sqrt(A3/a2)
    # upright: fit uv against a local frame
    if k==big[0]: loc=lambda p:np.array([p[0],p[2]])
    v3=np.vstack([V[list(F[i])] for i in q]);
    cen=C[q].mean(0)
    if abs(cen[0])>.03: tx,ty=v3[:,1]*np.sign(cen[0]),v3[:,2]
    else: tx,ty=np.arctan2(v3[:,0],-(v3[:,1]+.045))*.045,v3[:,2]
    X=pts*s;X=X-X.mean(0);Y=np.c_[tx,ty];Y=Y-Y.mean(0)
    M=X.T@Y;u,_,vt=np.linalg.svd(M)
    if np.linalg.det(u@vt)<0: vt[-1]*=-1
    R=u@vt
    X=X@R
    j=0
    for i in q: m=len(F[i]);U[i]=X[j:j+m].copy();j+=m
    info.append((k,len(q),A3,cen.round(3),X.min(0).round(4),X.max(0).round(4),'mirrored' if np.linalg.det(R)<0 else ''))
    print(info[-1])
pickle.dump(dict(U=U,inv=inv,order=big),open('uvskin.pkl','wb'))
