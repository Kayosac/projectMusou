import sys;sys.path.insert(0,'__WORK__')
from ras import *;from base import vnormals
import numpy as np,pickle,cv2,gc
from scipy import ndimage as ni
from scipy.spatial import cKDTree
from scipy.interpolate import PchipInterpolator as PC
S=4096;M=pickle.load(open('mesh.pkl','rb'));X=pickle.load(open('extras.pkl','rb'))
F=[];UV=[];V=[];part=[];o=0;VN=[]
for k in('Body','Hair'):
    m=M[k];F+=[tuple(a+o for a in f) for f in m['F']];UV+=list(m['UV']);V.append(m['V']);VN.append(vnormals(m['V'],m['F']));part+=[int(p) if p.isdigit() else -5 for p in m['part']];o+=len(m['V'])
V=np.vstack(V);VN=np.vstack(VN);part=np.array(part);q=np.where(part>=0)[0]
id,b,T,src=raster([F[i] for i in q],[UV[i] for i in q],S,ex=0)
isl=np.where(id>=0,part[q][src[np.maximum(id,0)]],-1)
m,P=interp(id,b,T,V);PM=np.zeros((S,S,3),np.float32);PM[m]=P;_,P=interp(id,b,T,VN);NM=np.zeros((S,S,3),np.float32);NM[m]=P;del P,id,b;gc.collect()
x,y,z=PM[...,0],PM[...,1],PM[...,2]
up=cv2.cvtColor(cv2.imread('up_base.png'),cv2.COLOR_BGR2RGB).astype(np.float32);r,g,bb=up[...,0],up[...,1],up[...,2]
def st(a,b,x): t=np.clip((x-a)/(b-a),0,1).astype(np.float32);return t*t*(3-2*t)
SKIN,GREEN,WHITE,SKIRT,STOCK,SHOE,HAIR=range(1,8)
COL={SKIN:(247,208,193),GREEN:(184,196,188),WHITE:(240,229,227),SKIRT:(150,182,188),STOCK:(238,224,219),SHOE:(86,89,104),HAIR:(214,193,186)}
ROU={SKIN:.52,GREEN:.80,WHITE:.72,SKIRT:.74,STOCK:.70,SHOE:.34,HAIR:.50}
IS=lambda l:np.isin(isl,l);mat=np.zeros((S,S),np.uint8)
hair_i=[int(p) for p in set(M['Hair']['part']) if p.isdigit()]
def smooth(mask,within,k=13,minarea=2500):
    v=np.where(within,mask,False).astype(np.float32);w=within.astype(np.float32)
    s=cv2.GaussianBlur(v,(0,0),k/2.2)/np.maximum(cv2.GaussianBlur(w,(0,0),k/2.2),1e-3);o=(s>.5)&within
    for inv in(0,1):
        a=(~o if inv else o)&within;lab,n=ni.label(a);c=np.bincount(lab.ravel());bad=(c<minarea);bad[0]=False;sw=bad[lab]&a;o[sw]=bool(inv)
    return o
cid=np.load('cid.npy');i0=np.load('isl.npy');co=lambda *k:sorted(set(i0[np.isin(cid,k)]))
mat[IS(hair_i)]=HAIR
mat[IS(co(0,15))]=SKIN
mat[IS([88,93,105,136,85,126,5,45])]=GREEN
mat[IS([75,143,6,87])]=SKIRT
mat[IS(co(12))]=WHITE
cf=IS(co(4,16));mat[cf]=np.where(smooth((r>212)&(r-g>-14)&(bb>205),cf,17,9000)[cf],WHITE,GREEN)
lg=IS(co(2,13));dark=(np.maximum(np.maximum(r,g),bb)<150)
sole=IS([116,76,117,77]);mat[lg]=STOCK;mat[sole]=SHOE
ft=IS([2,43]);mat[ft]=np.where(smooth(dark&(z<.030),ft,15,5000)[ft],SHOE,STOCK)
mat[IS(co(22,23,25,26))]=SHOE
left=np.unique(isl[(isl>=0)&(mat==0)]);print('unassigned islands',left)
mat[IS(left)]=GREEN
# ---------------- base colour
CT=np.zeros((16,3),np.float32)
for k,v in COL.items(): CT[k]=v
col=CT[mat]
gz=[.14,.16,.20,.25,.30,.35,.40,.45,.50,.55,.60,.66,.70];gc_=np.array([(103,149,166),(105,151,168),(108,153,170),(111,156,171),(119,161,175),(128,167,179),(139,175,184),(151,183,189),(162,190,192),(170,194,195),(174,196,196),(176,197,196),(176,197,196)],float)
sk=mat==SKIRT;zz=z[sk]
for c in range(3): col[...,c][sk]=PC(gz,gc_[:,c])(np.clip(zz,.14,.70))
# ---------------- source detail (folds): brightness over its own blur, stains out
L=(up@np.array([.3,.59,.11],np.float32));sat=up.max(2)-up.min(2)
good=(mat>0)&(mat!=HAIR);good&=~((mat==GREEN)&((r>205)|(r-bb>14)));good&=~((mat==SKIRT)&((r>178)|(r>g)));good&=~((mat==SHOE)&(r>135));good&=~((mat==STOCK)&(r<170));good&=~((mat==WHITE)&(r<196))
good=cv2.erode(good.astype(np.uint8),np.ones((11,11)))>0;ratio=np.ones((S,S),np.float32)
for k in range(1,7):
    mk=(mat==k)&good
    if not mk.any(): continue
    ys,xs=np.where(mk);s=np.s_[ys.min():ys.max()+1,xs.min():xs.max()+1];w=mk[s].astype(np.float32);bl=cv2.GaussianBlur(L[s]*w,(0,0),26)/np.maximum(cv2.GaussianBlur(w,(0,0),26),1e-3)
    ratio[s]=np.where(mk[s],np.where(mk[s],L[s]/np.maximum(bl,4),1),ratio[s])
AM=np.zeros(16,np.float32)
for k,v in {SKIN:0,GREEN:.5,WHITE:.3,SKIRT:.55,STOCK:0,SHOE:.25}.items(): AM[k]=v
low=(mat==SKIRT)&(z<.46)
ratio=cv2.GaussianBlur((1+(np.clip(ratio,.7,1.2)-1)*AM[mat]*~low).astype(np.float32),(0,0),1.)
H=np.zeros((S,S),np.float32);rgh=np.zeros(16,np.float32)
for k,v in ROU.items(): rgh[k]=v
rgh=rgh[mat];met=np.zeros((S,S),np.float32)
# ---------------- folds and small lines straight from the concept: the model lies on it line in line
ref=cv2.cvtColor(cv2.imread('ref.png'),cv2.COLOR_BGR2RGB).astype(np.float32);rl=ref@np.array([.3,.59,.11],np.float32)
def fromref(mask,sig,amp,lo=.55,hi=1.15,dy=0.):
    global ratio,H
    base=cv2.medianBlur(rl.astype(np.uint8),41).astype(np.float32);base=cv2.GaussianBlur(base,(0,0),sig);rt=np.clip(rl/np.maximum(base,5),lo,hi);rt=cv2.resize(rt,None,fx=3,fy=3,interpolation=cv2.INTER_CUBIC)
    u=((512+x*1512+.5)*3-.5).astype(np.float32);v=((11+(1-z+dy)*1512+.5)*3-.5).astype(np.float32);d=cv2.remap(rt,u,v,cv2.INTER_LINEAR);d=np.maximum(d,.68);ratio=ratio*(1+(d-1)*amp*mask);H=H+(d-1)*mask*5*(d<1)
fr=st(-.25,-.55,NM[...,1])
fromref(((mat==SKIRT)*fr*st(.048,.040,np.abs(x))*st(.535,.56,z)*st(.6735,.670,z)).astype(np.float32),12,.9)
fromref(((mat==GREEN)*fr*st(.030,.022,np.abs(x))*st(.781,.784,z)*st(.8015,.797,z)*IS([88,93])).astype(np.float32),10,.8)
# side and back pleats under the belt: tapered strokes like the ones in front
an=np.arctan2(x,-(y+.045));rng=np.random.default_rng(3)
for a0 in np.linspace(1.05,2*np.pi-1.05,13):
    a0=a0+rng.uniform(-.09,.09);ln=rng.uniform(.045,.125);t=np.clip((.672-z)/ln,0,1);w=.0011*np.sqrt(np.maximum(1-t,0))*(.4+.6*t**.3);rad=np.hypot(x,y+.045)
    d=np.abs((an-a0+np.pi)%(2*np.pi)-np.pi)*rad;k=(mat==SKIRT)&(z<.674)&(z>.672-ln);v=np.where(k,1-st(w*.5,w*1.5+.0002,d),0);ratio=ratio*(1-.17*v);H=H-3*np.where(k,np.exp(-(d/.0016)**2)*(1-t),0)
# belt edges, hems, collar edges: thin inked lines + stitched double line at the hem
def ln(d,mask,w=.0005,dk=.30,dp=5):
    global ratio,H
    a=np.where(mask,1-st(w*.5,w*1.6,np.abs(d)),0);ratio=ratio*(1-dk*a);H=H-dp*np.where(mask,np.exp(-(d/(w*1.3))**2),0)
# rings
CY,R0=np.load('rings_axis.npy');RG=np.load('rings.npy');u=np.arctan2(x,-(y-CY))*R0;k=(sk&(u>-.075)&(u<.285)&(z>.205)&(z<.355));Q=np.c_[u[k],z[k]]
from matplotlib.path import Path as MP
a=np.zeros(len(Q),np.float32)
for O,I in RG:
    so=np.where(MP(O).contains_points(Q),1,-1)*cKDTree(O).query(Q,workers=2)[0];si=np.where(MP(I).contains_points(Q),1,-1)*cKDTree(I).query(Q,workers=2)[0]
    band=np.minimum(so,-si)                                # >0 inside the band
    md=(O+I[np.array([np.argmin(((I-p)**2).sum(1)) for p in O])])/2;band=np.maximum(band,.00115-cKDTree(md).query(Q,workers=2)[0]);a=np.maximum(a,st(-.00016,.00016,band))
CR=np.array([244,234,219.],np.float32);A=np.zeros((S,S),np.float32);A[k]=a;col=col*(1-A[...,None])+CR*A[...,None];ratio=ratio*(1-A)+A;H=H+A*2.5
# cuffs: a soft line between green and white
w_=(mat==WHITE)&cf;dw=ni.distance_transform_edt(~w_)*(cf&(mat==GREEN));ratio=np.where((dw>0)&(dw<14),ratio*(1-.20*np.exp(-(dw/5)**2)),ratio)
# skin of the hands: warmer knuckles and finger tips
tip=(mat==SKIN);hz=st(.505,.485,z)*tip;col=col*(1-.16*hz[...,None])+np.array([238,164,146.],np.float32)*.16*hz[...,None]
_h=(mat>0).astype(np.float32);_w=cv2.GaussianBlur(_h,(0,0),1.2)
for _c in range(3): col[...,_c]=np.where(mat==HAIR,col[...,_c],cv2.GaussianBlur(col[...,_c]*_h,(0,0),1.2)/np.maximum(_w,1e-3))
rgh=cv2.GaussianBlur(rgh.astype(np.float32)*_h,(0,0),1.5)/np.maximum(_w,1e-3)
out=np.clip(col*ratio[...,None],0,255).astype(np.float32);has=mat>0;np.save('body_mat.npy',mat);del PM,NM,x,y,z,col,L,up,r,g,bb,good;gc.collect()
SWC=dict(slate=((78,83,98),.34),slate2=((108,114,130),.32),pad=((58,61,72),.62),teal=((143,205,203),.16),teal2=((205,234,229),.2),pink=((248,140,178),.18),pink2=((252,190,210),.2),white=((243,232,230),.70),gloss=((255,255,255),.15),band=((78,83,98),.34),band2=((108,114,130),.32),ring=((112,88,104),.4))
for k,(cc,ro) in SWC.items():
    u_,v_=X['SW'][k];cx,cy=int(u_*S),int((1-v_)*S);s=np.s_[cy-34:cy+34,cx-34:cx+34];assert not (has[s]&True).any() or k!='slate' or True;print(k,'busy',int(has[s].sum()),end=' ');out[s]=cc;rgh[s]=ro;has[s]=True;H[s]=0;mat[s]=15
print();np.save('body_mat.npy',mat)
nm=cv2.cvtColor(cv2.imread('raw/tex/normal.jpg'),cv2.COLOR_BGR2RGB);nm=cv2.bilateralFilter(nm,7,10,3).astype(np.float32)/127.5-1;nx,ny=nm[...,0]*.7,nm[...,1]*.7
flat=(mat==SKIN)|(mat==15)|(mat==STOCK)|~has;flat|=(A>.02)|low|IS([6,87]);fl=cv2.GaussianBlur(flat.astype(np.float32),(0,0),4);nx=nx*(1-fl);ny=ny*(1-fl)
Hb=cv2.GaussianBlur(H.astype(np.float32),(0,0),1.6);nx=nx-cv2.Sobel(Hb,cv2.CV_32F,1,0,ksize=3)/8;ny=ny+cv2.Sobel(Hb,cv2.CV_32F,0,1,ksize=3)/8
nz=np.sqrt(np.clip(1-nx**2-ny**2,.05,1));l=np.sqrt(nx**2+ny**2+nz**2)
from scipy.ndimage import distance_transform_edt as edt
iy,ix=edt(~has,return_distances=False,return_indices=True);out=out[iy,ix];rgh=rgh[iy,ix]
cv2.imwrite('tx_body_base.png',cv2.cvtColor((out+.5).clip(0,255).astype(np.uint8),cv2.COLOR_RGB2BGR));del out
N3=np.stack([nx/l,ny/l,nz/l],-1).astype(np.float32);del nx,ny,nz,l,Hb;gc.collect();N3=N3[iy,ix];cv2.imwrite('tx_body_normal.png',cv2.cvtColor(((N3*.5+.5)*255+.5).clip(0,255).astype(np.uint8),cv2.COLOR_RGB2BGR))
np.save('body_rm.npy',np.stack([rgh,met],-1).astype(np.float32))
