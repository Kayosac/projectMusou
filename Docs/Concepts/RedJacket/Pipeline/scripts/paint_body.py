import sys;sys.path.insert(0,'__WORK__')
from ras import *;from base import vnormals
import numpy as np,pickle,cv2,gc
from scipy import ndimage as ni
from scipy.spatial import cKDTree
S=4096;M=pickle.load(open('mesh.pkl','rb'));X=pickle.load(open('extras.pkl','rb'))
F=[];UV=[];V=[];part=[];o=0;VN=[]
for k in('Body','Hair'):
    m=M[k];F+=[tuple(a+o for a in f) for f in m['F']];UV+=list(m['UV']);V.append(m['V']);VN.append(vnormals(m['V'],m['F']));part+=[int(p) if p.isdigit() else -5 for p in m['part']];o+=len(m['V'])
V=np.vstack(V);VN=np.vstack(VN);part=np.array(part)
q=np.where(part>=0)[0]
id,b,T,src=raster([F[i] for i in q],[UV[i] for i in q],S,ex=0)
isl=np.where(id>=0,part[q][src[np.maximum(id,0)]],-1)
m,P=interp(id,b,T,V);PM=np.zeros((S,S,3),np.float32);PM[m]=P;_,P=interp(id,b,T,VN);NM=np.zeros((S,S,3),np.float32);NM[m]=P;del P,id,b;gc.collect()
x,y,z=PM[...,0],PM[...,1],PM[...,2]
up=cv2.cvtColor(cv2.imread('up_base.png'),cv2.COLOR_BGR2RGB).astype(np.float32)
r,g,bb=up[...,0],up[...,1],up[...,2]
def st(a,b,x): t=np.clip((x-a)/(b-a),0,1).astype(np.float32);return t*t*(3-2*t)
SKIN,RED,LAP,KNIT,SHORT,BELT,GLOVE,BOOT,CUFF,METAL,LIL,HRED=range(1,13)
COL={SKIN:(246,204,177),RED:(172,46,48),LAP:(46,40,42),KNIT:(37,34,35),SHORT:(76,67,71),BELT:(44,39,41),GLOVE:(38,34,36),BOOT:(37,33,35),CUFF:(174,52,53),METAL:(206,206,210),LIL:(210,196,208),HRED:(158,40,48)}
ROU={SKIN:.52,RED:.42,LAP:.44,KNIT:.86,SHORT:.88,BELT:.45,GLOVE:.50,BOOT:.30,CUFF:.42,METAL:.28,LIL:.50,HRED:.50}
IS=lambda l:np.isin(isl,l)
mat=np.zeros((S,S),np.uint8)
skinlike=(r>165)&(g>118)&(r-bb>22);redlike=(r-g>38)&~skinlike;dark=(np.maximum(np.maximum(r,g),bb)<95)&(r-g<26)
def smooth(mask,within,k=13,minarea=2500):
    """clean a source-colour mask inside `within`: median + no specks"""
    v=np.where(within,mask,False).astype(np.float32);w=within.astype(np.float32)
    s=cv2.GaussianBlur(v,(0,0),k/2.2)/np.maximum(cv2.GaussianBlur(w,(0,0),k/2.2),1e-3);o=(s>.5)&within
    for inv in(0,1):
        a=(~o if inv else o)&within;lab,n=ni.label(a);c=np.bincount(lab.ravel());bad=(c<minarea);bad[0]=False;sw=bad[lab]&a;o[sw]=bool(inv)
    return o
black=[0,1,34,35,75,76,77,80,81,107,108,109,119,120,121,122,123,125,159,160]
mat[IS(black)]=BOOT
mat[IS([110,161,112,158])]=SKIN
mat[IS([8,25,45,87,117,135,165,166])]=SHORT                           # belt loops
mat[IS([6,38,83,126])]=SHORT
mat[IS([134,118,7,163])]=BELT
mat[IS([88,169])]=KNIT
mat[IS([5,65,26,167,174,84,133,85,164,116,180])]=RED
mat[IS([36,78,79,124,39,127,128,131])]=METAL
mat[IS([10,86,92,170,47,93,137])]=LAP
fr=IS([40,91,43,42,44]);mat[IS([41,129,130,132])]=METAL
c,_=X['flower'];nearfl=np.linalg.norm(PM-c,axis=-1)<.027
rl=smooth(redlike&~((isl==43)&(nearfl|(z>.7125))),fr,15,6000);mat[fr]=LAP;mat[fr&rl]=RED
bt=IS([82,162,2,37]);mat[bt]=np.where(smooth(redlike&(z>.24),bt,15,4000)[bt],CUFF,BOOT)
hd=IS([111,74,3,67,24,73,4,66,113,181,114,115,182,183]);hs=smooth(skinlike,hd,15,1500);mat[hd]=np.where(hs[hd],SKIN,GLOVE)
mat[IS([113,181,114,115,182,183,24,73,4,66])]=GLOVE
HA=np.array([i for i in set(part.tolist()) if i>=0]);hair_i=set(int(p) for p in M['Hair']['part'] if p.isdigit());hr=IS(list(hair_i))
ghost0=np.linalg.norm(PM-X['pin'],axis=-1)<.0225
# hair: position on the lilac-red axis, skin leftovers only at the temple
A=np.array([196,182,192.]);R_=np.array([140,42,52.]);t=(((up-R_.astype(np.float32))@(A-R_).astype(np.float32))/((A-R_)@(A-R_))).astype(np.float32)
t=1-st(.26,.50,(r-g)/np.maximum(r,1));t[skinlike]=1;t[ghost0]=1
_r0=((t<.5)&(z<.942)&hr);_rm=smooth(_r0,hr,9,5000)&(cv2.dilate(_r0.astype(np.uint8),np.ones((25,25)))>0);t=np.where(_rm,0,1).astype(np.float32);w=cv2.GaussianBlur(hr.astype(np.float32),(0,0),3);tb=cv2.GaussianBlur(np.where(hr,t,0).astype(np.float32),(0,0),3)/np.maximum(w,1e-3)
tb=st(.30,.70,tb)
tem=hr&smooth(skinlike,hr,11,900)&(z<.925)&(np.abs(x)<.0475)&(y<-.004)&(np.abs(x)>.028)
mat[hr]=np.where(tb[hr]>.5,LIL,HRED);mat[tem]=SKIN
print('unassigned islands',np.unique(isl[(isl>=0)&(mat==0)]))
# ---------------- colour = flat material * local detail of the source (folds, inked lines), stains removed
L=(up@np.array([.3,.59,.11],np.float32))
fam={SKIN:skinlike,RED:redlike&(r<200)&(r>85),CUFF:redlike&(r>85),HRED:redlike,LIL:(np.abs(r-bb)<34)&(r>75)}
good=np.zeros((S,S),bool)
for k in range(1,13): good|=(mat==k)&(fam[k] if k in fam else dark if k!=METAL else False)
pin=X['pin'];ghost=np.linalg.norm(PM-pin,axis=-1)<.0225;good&=~(ghost&hr)
good=cv2.erode(good.astype(np.uint8),np.ones((9,9)))>0
lab=isl*16+mat;ratio=np.ones((S,S),np.float32)
sig=26;gw=good.astype(np.float32)
# blur per material class, islands are separated by gaps so bleeding is small
for k in range(1,13):
    if k==METAL: continue
    mk=(mat==k)&good
    if not mk.any(): continue
    ys,xs=np.where(mk);a,b2,c2,d2=ys.min(),ys.max()+1,xs.min(),xs.max()+1;s=np.s_[a:b2,c2:d2];w=mk[s].astype(np.float32)
    bl=cv2.GaussianBlur(L[s]*w,(0,0),sig)/np.maximum(cv2.GaussianBlur(w,(0,0),sig),1e-3);rt=np.where(mk[s],L[s]/np.maximum(bl,4),1)
    ratio[s]=np.where(mk[s],rt,ratio[s])
amp={SKIN:.0,RED:.95,CUFF:.6,LAP:.6,KNIT:.5,SHORT:.6,BELT:.5,GLOVE:.6,BOOT:.45,LIL:1.,HRED:.9}
AM=np.zeros(16,np.float32)
for k,v in amp.items(): AM[k]=v
ratio=(1+(np.clip(ratio,.55,1.25)-1)*AM[mat]).astype(np.float32)
ratio=cv2.GaussianBlur(ratio,(0,0),1.0)
CT=np.zeros((16,3),np.float32)
for k,v in COL.items(): CT[k]=v
col=CT[mat]
hm=hr&~tem;col[hm]=(CT[HRED]*(1-tb[...,None])+CT[LIL]*tb[...,None])[hm]
H=np.zeros((S,S),np.float32)                        # height for extra normal detail, in texels
rgh=np.zeros(16,np.float32)
for k,v in ROU.items(): rgh[k]=v
rgh=rgh[mat];met=(mat==METAL).astype(np.float32)
# ---------------- hair strands radiating from the whorl
wh=np.array([.012,-.028,.985]);d=PM-wh;az=np.arctan2(d[...,0],-d[...,1]);rad=np.linalg.norm(d,axis=-1)
rng=np.random.default_rng(5);n1=rng.normal(size=4096);n1=ni.gaussian_filter1d(n1,2.2,mode='wrap');n1/=n1.std();n2=rng.normal(size=4096);n2=ni.gaussian_filter1d(n2,9,mode='wrap');n2/=n2.std()
u=((az/(2*np.pi)+.5+.012*np.sin(rad*60)+.02*rad*8*np.sin(az*3))*4096)
def smp(n,u): i=np.floor(u).astype(int);f=u-i;return n[i%4096]*(1-f)+n[(i+1)%4096]*f
sr=smp(n1,u)*.55+smp(n2,u*1.0)*.75
scv=pickle.load(open('head4.pkl','rb'))['parts'][-1][1];ds=np.zeros((S,S),np.float32)+.05;ds[hr]=cKDTree(scv).query(PM[hr],workers=2)[0]
fade=st(.012,.035,rad)*st(.030,.014,ds);sr=np.clip(sr,-2,2)*fade
ratio=np.where(hm,ratio*(1+.030*sr),ratio);H=np.where(hm,sr*.50,H)
rgh=np.where(hm,rgh+.03*sr,rgh)
# lilac tips a little lighter at the top, cooler below: soft vertical tint
tint=st(.90,.985,z)[...,None];col=np.where(hm[...,None],col*(1-.05*(1-tint)*np.array([1,1,.4],np.float32)),col).astype(np.float32);del tint,az,rad,d,u;gc.collect()
# ---------------- jacket seams on the back and sleeves cap
def seam(dist,mask,w=.00042,stitch=None,along=None,dk=.45,dp=6):
    global ratio,H
    a=mask*(1-st(w*.5,w*1.5,np.abs(dist)));ratio=ratio*(1-dk*a);H=H+(-dp*mask*np.exp(-(dist/(w*1.2))**2))
    if along is not None:
        for sgn in(1,-1):
            e=mask*(1-st(.00018,.00040,np.abs(dist-sgn*.0017)))*(np.mod(along,.0036)<.0024);ratio=ratio*(1+.26*e);H=H+1.6*e
back=(isl==174)&(NM[...,1]>.25)
yk=.7985+.0045*np.cos(np.clip(np.abs(x)/.09,0,1)*np.pi/2)
seam(z-yk,back&(np.abs(x)<.084),along=x+1)
lowr=back&(z<yk)&(z>.7015)
seam(x,lowr,along=z+1)
seam(np.abs(x)-(.0445+(.80-z)*.09),lowr,along=z+1)
# shorts: fly, pleats, pockets, back seams
sho=IS([83,126]);fr_=sho&(NM[...,1]<-.15)&(z>.5345)&(z<.630);bk_=sho&(NM[...,1]>.15)&(z>.5345)&(z<.630)
seam(x,fr_&(z>.553),along=None,dk=.4)
seam(x+.0105*np.sqrt(np.clip((z-.566)/.012,0,1)),fr_&(z>.566),w=.00025,dk=.3,dp=3)
for xp,lk in((.0265,.052),(.0420,.066)):
    seam(np.abs(x)-(xp+(.628-z)*.17),fr_*st(.628-lk,.628-lk*.55,z),w=.0006,dk=.42,dp=9)
seam(z-(.600+(np.abs(x)-.058)*-1.5),fr_&(np.abs(x)>.050),w=.0004,dk=.4,along=np.abs(x)*1.8)
seam(x,bk_,dk=.4,along=z+1);seam(z-(.606+np.abs(x)*.10),bk_&(np.abs(x)<.080),dk=.35,along=x+1)
# turtleneck: ribbed collar
rb=IS([169,88])&(z>.8265)&(z<.8465);an=np.arctan2(x,-(y+.003));rp=np.sin(an*64);H=H+np.where(rb,rp*2.2,0);ratio=ratio*np.where(rb,1+.10*rp,1)
# ---------------- petal + swatches
def px(rx,ry,w,h): k=S//1024;return np.s_[ry*k:(ry+h)*k,rx*k:(rx+w)*k]
x0,y0,w0,h0=X['PET'];s=px(x0,y0,w0,h0);hh=h0*S//1024;Y,Xx=np.mgrid[0:hh,0:hh]/hh;c_=np.abs(Xx-.5)*2
pc=np.array([128,36,40.])*(1-st(0,.45,Y))[...,None]+np.array([198,62,64.])*st(0,.45,Y)[...,None];pc*=(1-.10*np.exp(-((np.mod(Xx*7+.5,1)-.5)/.12)**2)*st(0,.3,Y))[...,None];pc*=(1-.18*st(.75,1,c_))[...,None]
_h=(mat>0).astype(np.float32);_w=cv2.GaussianBlur(_h,(0,0),1.5)
for _c in range(3): col[...,_c]=cv2.GaussianBlur(col[...,_c]*_h,(0,0),1.5)/np.maximum(_w,1e-3)
rgh=cv2.GaussianBlur(rgh.astype(np.float32)*_h,(0,0),1.5)/np.maximum(_w,1e-3);del _h,_w
out=np.clip(col*ratio[...,None],0,255).astype(np.float32);has=mat>0;np.save('body_mat.npy',mat);del PM,NM,x,y,z,col,L,up,r,g,bb,t,tb,w,sr,good,gw,lab;gc.collect()
pad=np.s_[max(y0*4-8,0):(y0+h0)*4+8,max(x0*4-8,0):(x0+w0)*4+8]
out[s]=pc;has[s]=True;rgh[s]=.55;met[s]=0;H[s]=0
for k,cc,ro,mt in(('silver',(206,208,214),.28,1),('dark',(70,70,76),.4,1),('yellow',(226,178,92),.55,0),('black',(158,40,48),.5,0)):
    u_,v_=X['SW'][k];cx,cy=int(u_*1024),int((1-v_)*1024);s=px(cx-14,cy-14,28,28);out[s]=cc;rgh[s]=ro;met[s]=mt;has[s]=True;H[s]=0
# ---------------- normal map: clean source, stains flattened, plus own height
nm=cv2.cvtColor(cv2.imread('raw/tex/normal.jpg'),cv2.COLOR_BGR2RGB)
nm=cv2.bilateralFilter(nm,5,8,2);nm=cv2.resize(nm,(S,S),interpolation=cv2.INTER_CUBIC).astype(np.float32)/127.5-1
nx,ny=nm[...,0],nm[...,1]
flat=(mat==SKIN)|(mat==METAL)|(ghost&hr)|~has|IS([134,109,122,88])
fl=cv2.GaussianBlur(flat.astype(np.float32),(0,0),4);nx=nx*(1-fl);ny=ny*(1-fl)
Hb=cv2.GaussianBlur(H.astype(np.float32),(0,0),1.6);gx=cv2.Sobel(Hb,cv2.CV_32F,1,0,ksize=3)/8;gy=cv2.Sobel(Hb,cv2.CV_32F,0,1,ksize=3)/8
nx=nx-gx;ny=ny+gy                                   # +Y up (OpenGL, Unity)
nz=np.sqrt(np.clip(1-nx**2-ny**2,.05,1));ln=np.sqrt(nx**2+ny**2+nz**2)
from scipy.ndimage import distance_transform_edt as edt
iy,ix=edt(~has,return_distances=False,return_indices=True)
out=out[iy,ix];rgh=rgh[iy,ix];met=met[iy,ix]
cv2.imwrite('tx_body_base.png',cv2.cvtColor((out+.5).clip(0,255).astype(np.uint8),cv2.COLOR_RGB2BGR))
del out;N3=np.stack([nx/ln,ny/ln,nz/ln],-1).astype(np.float32);del nx,ny,nz,ln,gx,gy,Hb;gc.collect();N3=N3[iy,ix];cv2.imwrite('tx_body_normal.png',cv2.cvtColor(((N3*.5+.5)*255+.5).clip(0,255).astype(np.uint8),cv2.COLOR_RGB2BGR))
np.save('body_rm.npy',np.stack([rgh,met],-1).astype(np.float32))
