import sys;sys.path.insert(0,'__WORK__')
from base import *;import numpy as np,pickle
H=pickle.load(open('head4.pkl','rb'));B=pickle.load(open('body1.pkl','rb'));X=pickle.load(open('extras.pkl','rb'));K=pickle.load(open('uvskin.pkl','rb'))
NE_T=len(H['TH'])
# ---------- FACE mesh
sc=3.55;order=K['order'];place={0:('c',.5,.728),1:(0,.375,.265),2:(0,.485,.265),3:(0,.56,.405),4:(0,.605,.265),5:(0,.705,.265)}
U=[None]*len(K['U'])
for r,k in enumerate(order):
    q=np.where(K['inv']==k)[0];P=np.vstack([K['U'][i] for i in q]);mid=(P.min(0)+P.max(0))/2;cx,cy=place[r][1:]
    for i in q: U[i]=(K['U'][i]-mid)*sc+[cx,cy]
R=dict(eye=(.01,.01,.30,.30),cavity=(.33,.01,.20,.15),tongue=(.55,.01,.10,.10),teethU=(.67,.01,.20,.05),teethL=(.67,.08,.20,.05),scalp=(.78,.22,.205,.215))
SWF=dict(lash=(.92,.03),brow=(.92,.08),hl=(.92,.13),blush=(.92,.18),silver=(.97,.03))
def grid_uv(F,uof,rect,wrap=None):
    out=[]
    for f in F:
        u=np.array([uof[v] for v in f],float)
        if wrap and u[:,0].max()-u[:,0].min()>.5: u[u[:,0]<.5,0]+=1
        out.append(np.c_[rect[0]+rect[2]*np.clip(u[:,0],0,1),rect[1]+rect[3]*np.clip(u[:,1],0,1)])
    return out
V=[];F=[];UV=[];PT=[];off={}
nL=len(H['upm']);NA=H['NA']
for n,v,f,u in H['parts']:
    off[n]=len(V) if not V else sum(len(x) for x in V)
    if n=='skin': uv=U
    elif n=='eye': uv=[np.asarray(a)*.94*R['eye'][2]+[R['eye'][0]+R['eye'][2]/2,R['eye'][1]+R['eye'][3]/2] for a in u]
    elif n=='cavity': uv=grid_uv(f,[((i%nL)/(nL-1) if i<len(v)-1 else .5,1-(i//nL)/(len(v)//nL)) for i in range(len(v))],R[n],1)
    elif n=='tongue': uv=grid_uv(f,[((i%9)/8,1-(i//9)/11) for i in range(len(v))],R[n],1)
    elif n in('teethU','teethL'): uv=grid_uv(f,[((i//5)/16,[1,.5,0,0,1][i%5]) for i in range(len(v))],R[n])
    elif n=='scalp': uv=grid_uv(f,[((i%NA)/(NA-1) if i else .5,1-(i//NA)/13) for i in range(len(v))],R[n],1)
    else: uv=[np.repeat(np.array([SWF[n]]),len(q),0) for q in f]
    o=sum(len(x) for x in V);V.append(v);F+= [tuple(int(a)+o for a in q) for q in f];UV+=[np.asarray(a,float) for a in uv];PT+=[n]*len(f)
for p in X['parts']:
    if p['mesh']!='face': continue
    o=sum(len(x) for x in V);V.append(p['V']);F+=[tuple(a+o for a in q) for q in p['F']];UV+=[np.repeat(np.array([SWF['silver']]),len(q),0) for q in p['F']];PT+=[p['name']]*len(p['F'])
FV=np.vstack(V);nface=len(FV)
SHP={}
for k in H['names']:
    D=np.zeros_like(FV)
    for n,_,_,_ in H['parts']: D[off[n]:off[n]+len(H['shapes'][k][n])]=H['shapes'][k][n]
    SHP[k]=D
face=dict(V=FV,F=F,UV=UV,part=np.array(PT),shapes=SHP,off=off)
def comb(name):
    b=B[name];V=[b['V']];F=list(b['F']);UV=list(b['UV']);P=[int(i) for i in b['isl']]
    for p in X['parts']:
        if p['mesh']!=name: continue
        o=sum(len(x) for x in V);V.append(p['V']);F+=[tuple(a+o for a in q) for q in p['F']];UV+=list(p['UV']);P+=[p['name']]*len(p['F'])
    return dict(V=np.vstack(V),F=F,UV=UV,part=np.array([str(x) for x in P]))
M=dict(Face=face,Body=comb('body'),Hair=comb('hair'),R=R,SWF=SWF)
for k in('Face','Body','Hair'): print(k,len(M[k]['V']),'verts',len(M[k]['F']),'faces',sum(len(f)-2 for f in M[k]['F']),'tris')
pickle.dump(M,open('mesh.pkl','wb'))
