import bpy,bmesh,numpy as np
from scipy.spatial import cKDTree
bpy.ops.wm.read_factory_settings(use_empty=True)
bpy.ops.import_scene.fbx(filepath='raw/model.fbx')
me=bpy.data.objects[0].data
isl=np.load('isl.npy');bm=bmesh.new();bm.from_mesh(me);bm.faces.ensure_lookup_table();bm.verts.ensure_lookup_table()
V=np.array([v.co[:] for v in bm.verts])
def vs(ii): return sorted({v.index for f in bm.faces if isl[f.index] in ii for v in f.verts})
F=vs([23,49]);A=V[F]
t=cKDTree(A);d,_=t.query(A*[-1,1,1]);print('face asym',np.percentile(d,[50,75,90,95,99,100]).round(4),len(F))
allt=cKDTree(V);d,_=allt.query(V*[-1,1,1])
for n,m in (('body',V[:,2]<.84),('head',V[:,2]>=.84)): print(n,np.percentile(d[m],[50,90,99]).round(5))
# boundary edges of island 23 set
E=[e for e in bm.edges if any(isl[f.index]==23 for f in e.link_faces) and (len(e.link_faces)==1 or any(isl[f.index]!=23 for f in e.link_faces))]
print('bnd23',len(E))
# chain loops
adj={}
for e in E:
    a,b=e.verts[0].index,e.verts[1].index;adj.setdefault(a,[]).append(b);adj.setdefault(b,[]).append(a)
seen=set()
for s in adj:
    if s in seen: continue
    st=[s];c=[]
    seen.add(s)
    while st:
        x=st.pop();c.append(x)
        for y in adj[x]:
            if y not in seen: seen.add(y);st.append(y)
    P=V[c];print('loop',len(c),P.min(0).round(4),P.max(0).round(4))
    if len(c)<45: print(P[np.argsort(P[:,0])].round(4).tolist())
eye=vs([51]);P=V[eye];c=P.mean(0);A=np.c_[2*P,np.ones(len(P))];s=np.linalg.lstsq(A,(P**2).sum(1),rcond=None)[0];print('eye sphere',s[:3],np.sqrt(s[3]+s[:3]@s[:3]))
for i in (48,97,98,138,139,142,19): 
    P=V[vs([i])];print(i,len(P),P.min(0).round(4),P.max(0).round(4))
# open boundary all
E=[e for e in bm.edges if len(e.link_faces)==1];print('open',len(E))
E=[e for e in bm.edges if len(e.link_faces)>2];print('nonman',[(tuple(np.round((V[e.verts[0].index]+V[e.verts[1].index])/2,3)),[int(isl[f.index]) for f in e.link_faces]) for e in E])
