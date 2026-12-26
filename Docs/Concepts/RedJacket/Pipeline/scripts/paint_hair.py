"""hair is painted from the growth field (hfield.npz): colour, border and strokes follow the strands, not the UV islands"""
import sys;sys.path.insert(0,'__WORK__')
from ras import *;import numpy as np,cv2,pickle,gc
from scipy import ndimage as ni
from scipy.spatial import cKDTree
S=4096;D=np.load('hfield.npz');V,T,TU,s,cs,sn,br,vn=[D[k] for k in('V','T','TU','s','cs','sn','br','vn')];n=len(V)
def st(a,b,x): t=np.clip((x-a)/(b-a),0,1).astype(np.float32);return t*t*(3-2*t)
# ---- how fast the strand angle turns per metre: keeps strokes the same width everywhere
P=V[T];N=np.cross(P[:,1]-P[:,0],P[:,2]-P[:,0]);A2=np.linalg.norm(N,axis=1);Nu=N/np.maximum(A2,1e-13)[:,None]
G=np.stack([np.cross(Nu,P[:,2]-P[:,1]),np.cross(Nu,P[:,0]-P[:,2]),np.cross(Nu,P[:,1]-P[:,0])],1)/np.maximum(A2,1e-9)[:,None,None]
gc_=np.einsum('ti,tid->td',cs[T],G);gs_=np.einsum('ti,tid->td',sn[T],G);rr=np.hypot(cs,sn)[T].mean(1)
ga=np.sqrt((gc_**2).sum(1)+(gs_**2).sum(1))/np.maximum(rr,.05)
va=np.zeros(n);w=np.zeros(n)
for i in range(3): np.add.at(va,T[:,i],np.log(ga+2)*A2);np.add.at(w,T[:,i],A2)
va/=np.maximum(w,1e-15);from scipy.sparse import coo_matrix
Ad=coo_matrix((np.ones(3*len(T)),(T.ravel(),np.roll(T,1,1).ravel())),(n,n)).tocsr();Ad=Ad+Ad.T;dg=np.asarray(Ad.sum(1)).ravel()
for _ in range(40): va=.5*va+.5*(Ad@va)/dg
# ---- which locks are red
RED=[0,13,14,15,16,24,26,28,30];force=np.where(br<0,0,np.where(np.isin(br,RED),-1,1))
# stray unlabelled crumbs inside a lock belong to that lock
from scipy.sparse.csgraph import connected_components
_u=np.where(br<0)[0];_c,_l=connected_components(Ad[_u][:,_u],False);_z=np.bincount(_l)
for k in np.where(_z<1500)[0]:
    v=_u[_l==k];nb=np.unique(Ad[v].indices);nb=nb[br[nb]>=0]
    if len(nb): force[v]=np.sign(force[nb].sum()) or 1
# true-width coordinate around the head (metres), smooth and monotone
import hphi;from scipy.interpolate import PchipInterpolator
_a,_p=hphi.phi(.150,.190);_g=np.arange(0,_p[-1],.0045);_ag=np.interp(_g,_p,_a);_ag=np.maximum.accumulate(ni.gaussian_filter1d(_ag,.8,mode='nearest')+np.arange(len(_ag))*1e-4);PH=PchipInterpolator(_ag,_g,extrapolate=False);DP=PH.derivative()
# lilac/red border: (phi, way from the whorl). notches go up between lilac locks, tips go down over the red ones
B=np.array([(.066,.168),(.096,.168),(.109,.182),(.124,.160),(.1575,.200),(.1845,.158),(.2149,.215),(.230,.172),(.247,.218),(.267,.160),(.299,.206),(.311,.182),(.324,.199),(.345,.160),(.357,.200),(.3705,.150),(.3785,.30)])
def border(ph):
    """steep at both ends: tips and notches are pointed like cut hair"""
    i=np.clip(np.searchsorted(B[:,0],ph)-1,0,len(B)-2);t=np.clip((ph-B[i,0])/(B[i+1,0]-B[i,0]),0,1)
    g=.5+np.arcsin(2*t-1)/np.pi;g=.62*g+.38*t;o=B[i,1]+(B[i+1,1]-B[i,1])*g;return np.where(ph>B[-1,0],.30,np.where(ph<B[0,0],B[0,1],o))
# ---- texels
id,b,TT,src=raster([tuple(t) for t in T],list(TU),S,ex=0);m=id>=0
def I(A): return interp(id,b,TT,A)[1].astype(np.float32)
s_=I(s)[:,0];c_=I(cs)[:,0];q_=I(sn)[:,0];an=np.arctan2(q_,c_);la=I(va)[:,0];PX=I(V);NX=I(vn);NX/=np.maximum(np.linalg.norm(NX,axis=1,keepdims=True),1e-6)
fo=force[TT[id[m]]];f_all=fo.sum(1);deg=np.degrees(an)
print('hair texels',m.sum())
d3=deg%360;ph=PH(d3).astype(np.float64);ph=np.where(np.isfinite(ph),ph,np.where(d3>180,.43,0.));dp=np.nan_to_num(DP(d3))*180/np.pi*np.exp(la)      # phi per metre, about 1
back=(d3>35)&(d3<330);w_=.00040*np.maximum(dp,.3)*st(.194,.200,s_);bd=np.where(back,np.minimum(np.minimum(border(ph-w_),border(ph+w_)),border(ph)),.30);e=2e-4;slope=(border(ph+e)-border(ph-e))/(2*e)
ds=(bd-s_)/np.sqrt(1+np.minimum((slope*np.maximum(dp,.3))**2,1e6))              # signed distance to the border, + lilac
under=(deg>-48)&(deg<-12);ds=np.where(under,np.minimum(ds,(.158-s_)),ds)
# behind the left ear: red climbs each lock as a wedge along its own axis, lilac comes down between them; the neck side is red
EAR=[((.058,.003,.854),.152),((.062,.031,.861),.146)];bl=np.full(len(s_),.184)
for t0,top in EAR:
    k_=int(np.argmin(np.linalg.norm(V-np.array(t0),axis=1)));near=(np.linalg.norm(V-V[k_],axis=1)<.034);r_=near&(np.abs(s-(s[k_]-.024))<.003);c0=V[r_].mean(0);u_=c0-V[k_];u_/=np.linalg.norm(u_)
    d_=PX-V[k_].astype(np.float32);lat=np.linalg.norm(np.cross(d_,u_),axis=1);far=np.clip(np.linalg.norm(d_,axis=1)-.050,0,1);bl=np.minimum(bl,top+1.25*np.maximum(lat-.0008,0)+far*4);print('ear lock',V[k_].round(3),round(float(s[k_]),3),c0.round(3))
ear=(d3>35)&(d3<330)&(ph<.120)&(PX[:,0]>.02)&(PX[:,2]<.915);ds=np.where(ear,np.minimum(np.where(ph<.109,1,(border(ph)-s_)/2),(bl-s_)/2.1),ds)
rn=np.hypot(PX[:,0],PX[:,1]-.005);ds=np.where(PX[:,0]>.015,np.minimum(ds,np.maximum(np.maximum(rn-.052,PX[:,2]-.892),PX[:,1]-.022)),ds)
# lilac locks keep their colour over the whole bulge, up to where they leave the head
for k in(12,21,5,29):
    q=br==k;sd=s[q].min();r_=q&(s<sd+.003);c0=V[r_].mean(0);R_=np.percentile(np.linalg.norm(V[r_]-c0,axis=1),92);ov=(vn[r_]).mean(0);od=c0-np.array([0,.012,c0[2]]);od/=np.linalg.norm(od);c1=c0+od*R_*.35
    sp=R_*1.12-np.linalg.norm(PX-c1.astype(np.float32),axis=1);ds=np.maximum(ds,np.where(sp>-.002,np.minimum(sp,s_-(sd-.03)),-1))
ds=np.where(f_all>=2,.01,np.where(f_all<=-2,-.01,ds))
ds=ds-.0002*(np.abs(ds)<.0099)
for sg in(1,-1):                                                              # no specks
    t_=np.zeros((S,S),bool);t_[m]=ds*sg>0;lb,nl=ni.label(t_);ct=np.bincount(lb.ravel());bad=(ct<260);bad[np.unique(lb[ni.binary_dilation(~m,iterations=2)])]=False;bad[0]=False;bd_=bad[lb][m];print('specks',nl,int(bd_.sum()));ds=np.where(bd_,-sg*.0006,ds)
lil=st(-.00012,.00012,ds)
# ---- strokes: 2D noise, long along the strand, width kept by choosing the octave from the local angle gradient
rng=np.random.default_rng(11)
def table(k,seed):
    r=np.random.default_rng(seed*97+k);t=r.normal(size=(2**k,40)).astype(np.float32);t=ni.gaussian_filter1d(t,.8,axis=0,mode='wrap');t=ni.gaussian_filter1d(t,1.1,axis=1,mode='wrap');return t/t.std()
def strokes(lam,seed,ls):
    lv=np.log2(2*np.pi/(lam*np.exp(la)));lv=np.clip(lv,2,13.99);k0=np.floor(lv).astype(int);fr=lv-k0;o=np.zeros(len(la),np.float32)
    for k in range(k0.min(),k0.max()+2):
        w=np.where(k0==k,1-fr,0)+np.where(k0==k-1,fr,0);q=w>0
        if not q.any(): continue
        t=table(k,seed);u=(an[q]/(2*np.pi)%1)*2**k;v=(s_[q]/ls)%40
        o[q]+=(w[q]*ni.map_coordinates(t,[u,v],order=1,mode='grid-wrap')).astype(np.float32)
    return o
fine=strokes(.0011,1,.050);mid=strokes(.0032,2,.040);big=strokes(.0085,3,.045)
tone=.45*fine+.65*mid+.55*big;tone=np.clip(tone,-2.2,2.2)
# ---- inked creases of the sculpt
M=pickle.load(open('mesh.pkl','rb'))['Hair'];HF=[M['F'][i] for i in range(len(M['F'])) if M['part'][i].isdigit()];HV=M['V']
from base import fnormals
from collections import defaultdict
FN=fnormals(HV,HF);FU=FN/np.maximum(np.linalg.norm(FN,axis=1,keepdims=True),1e-15);FC=np.array([HV[list(f)].mean(0) for f in HF]);ed=defaultdict(list)
for i,f in enumerate(HF):
    for a,b_ in zip(f,f[1:]+f[:1]): ed[(min(a,b_),max(a,b_))].append(i)
cp=[];cw=[];cl=[]
for (a,b_),l in ed.items():
    if len(l)!=2: continue
    i,j=l;dt=FU[i]@FU[j];conc=(FC[j]-FC[i])@FU[i]>0
    ang=np.degrees(np.arccos(np.clip(dt,-1,1)))
    if conc and ang>14:
        for t in np.linspace(0,1,12): cp.append(HV[a]*(1-t)+HV[b_]*t);cw.append(min(1,(ang-14)/26));cl.append(np.linalg.norm(HV[a]-HV[b_])/12)
cp=np.array(cp);cw=np.array(cw);cl=np.array(cl);kt=cKDTree(cp);tau=.0045
W_=np.array([sum(cw[j]*cl[j]*np.exp(-((cp[j]-cp[i])**2).sum(1)/tau**2))/(tau*1.7725) if len(j) else 0 for i,j in enumerate(kt.query_ball_point(cp,2.2*tau))]);W_=np.clip(W_*1.05-.28,0,.75)/.75
dd,ii=kt.query(PX,distance_upper_bound=.004,workers=2);ok=np.isfinite(dd);cr=np.zeros(len(s_),np.float32);cr[ok]=W_[ii[ok]]**1.3*np.exp(-(dd[ok]/(.0004+.0006*W_[ii[ok]]))**2)
print('crease points',len(cp))
# ---- strand partings: from every notch up towards the whorl, plus free ones on smooth areas
def line(dv,s0,s1,wd):
    t=np.clip((s_-s0)/(s1-s0),0,1);sh=np.maximum(np.sin(np.pi*t),0);wt=wd*sh**.6*(.3+.7*t);w1=np.maximum(wt,.00030);al=np.clip(wt/.00030,0,1);q=(s_>s0)&(s_<s1)
    return np.where(q,al*(1-st(w1*.4,w1*1.3,dv)),0),np.where(q,np.exp(-(dv/.0034)**2)*sh**.8*(.3+.7*t),0)
ink=np.zeros(len(s_),np.float32);halo=ink.copy()
for p0,s1 in B[1:-1]:
    if s1>.173 or p0<.13: continue
    i_,h_=line(np.abs(ph-p0)/np.maximum(dp,.2),s1-.105,s1+.003,.00046);q=back;ink=np.maximum(ink,i_*q*.85);halo=np.maximum(halo,h_*q)
for p0,s0,s1 in((.157,.10,.170),(.211,.07,.160),(.246,.06,.150),(.2965,.07,.165),(.322,.09,.165),(.357,.09,.160)):
    i_,h_=line(np.abs(ph-p0)/np.maximum(dp,.2),s0,s1,.00030);ink=np.maximum(ink,i_*back*.5);halo=np.maximum(halo,h_*back*.45)
for a0,s0,s1 in((48,.045,.105),(37,.04,.118),(4.2,.075,.140),(7.6,.070,.150),(10.4,.075,.140),(12.6,.065,.118)):
    i_,h_=line(np.abs((deg-a0+180)%360-180)*np.pi/180/np.exp(la),s0,s1,.00036);ink=np.maximum(ink,i_*.6);halo=np.maximum(halo,h_*.7)
# ---- colour
LI=np.array([211,195,205.],np.float32);LS=np.array([163,143,158.],np.float32);LH=np.array([237,222,230.],np.float32);LK=np.array([128,108,124.],np.float32)
RE=np.array([168,46,51.],np.float32);RS=np.array([104,26,36.],np.float32);RK=np.array([78,18,28.],np.float32);RH=np.array([190,66,66.],np.float32)
ao=cv2.resize(cv2.imread('ao_body.png',0),(S,S),interpolation=cv2.INTER_CUBIC)[m].astype(np.float32)/255;occ=1-np.clip(ao/.92,0,1)
shade=np.clip(.62*occ**1.15+.26*halo+.10*np.clip(-tone,0,2)*st(.03,.08,s_),0,1)
ly=LI*(1-shade[:,None])+LS*shade[:,None];ly=ly*(1+.017*tone*st(.02,.06,s_))[:,None]
# soft light band like on the sheet: jagged along the strands, only on surfaces that look up or outwards
zc=.948+.0045*np.clip(big,-1.5,1.5);up_=.006+.006*np.clip(mid,-1.4,1.6)+.003*np.clip(fine,-1.5,1.5);hb=st(zc-up_-.0045,zc-up_+.0005,PX[:,2])*(1-st(zc+.5*up_-.001,zc+.5*up_+.004,PX[:,2]))*st(-.2,.5,big+.9)
hb*=st(-.15,.30,NX[:,2])*(1-st(.0,.30,occ))*(1-np.maximum(ink,cr))*np.where(f_all>0,.4,1)
ly=ly*(1-.42*hb[:,None])+LH*.42*hb[:,None]
k=np.clip(np.maximum(ink*.62,cr*.60),0,1)[:,None];ly=ly*(1-k)+LK*k
# lilac tips get a little deeper where they lie over the red
edge=np.exp(-np.clip(ds,0,1)/.0007)*(ds<.006);ly=ly*(1-.30*edge[:,None])+LK*.30*edge[:,None]
und=np.where(ds<0,np.exp(ds/.0042),0)                                       # shadow of the lilac locks on the red
rs=np.clip(.75*occ**1.1+.62*und+.13*np.clip(-tone,0,2),0,1);rd=RE*(1-rs[:,None])+RS*rs[:,None];rd=rd*(1+.030*tone)[:,None]
rh=np.clip(tone-.6,0,1)*st(-.012,-.022,ds)*(1-occ)*.35;rd=rd*(1-rh[:,None])+RH*rh[:,None];k=np.clip(cr*.5,0,1)[:,None];rd=rd*(1-k)+RK*k
col=(rd*(1-lil[:,None])+ly*lil[:,None]).clip(0,255)
# ---- height: strokes, partings and the step where lilac locks lie on red ones
hgt=.42*fine*st(.012,.04,s_)+.55*mid*st(.02,.05,s_)-4.0*ink-1.6*cr+7.*st(-.0004,.0008,ds)*np.where(np.abs(ds)<.0099,1,1)
base=cv2.cvtColor(cv2.imread('tx_body_base.png'),cv2.COLOR_BGR2RGB);nm=cv2.cvtColor(cv2.imread('tx_body_normal.png'),cv2.COLOR_BGR2RGB);rm=np.load('body_rm.npy')
H=np.zeros((S,S),np.float32);H[m]=hgt;iy,ix=ni.distance_transform_edt(~m,return_distances=False,return_indices=True);H=H[iy,ix]
H=cv2.GaussianBlur(H,(0,0),1.5);gx=cv2.Sobel(H,cv2.CV_32F,1,0,ksize=3)/8;gy=cv2.Sobel(H,cv2.CV_32F,0,1,ksize=3)/8
nx,ny=-gx,gy;ln=np.sqrt(nx*nx+ny*ny+1);NN=np.stack([nx/ln,ny/ln,1/ln],-1)
C=np.zeros((S,S,3),np.float32);C[m]=col;C=C[iy,ix];Rg=np.zeros((S,S),np.float32);Rg[m]=.50-.03*np.clip(tone,-1,1)*lil+.06*(1-lil);Rg=Rg[iy,ix]
mat=np.load('body_mat.npy');other=(mat>0)&~m                                   # everything else on the atlas stays as it is
d_h=ni.distance_transform_edt(~m);d_o=ni.distance_transform_edt(~other);own=m|((d_h<d_o)&(d_h<24)&~other)
base[own]=(C[own]+.5).clip(0,255).astype(np.uint8);nm[own]=((NN[own]*.5+.5)*255+.5).clip(0,255).astype(np.uint8);rm[own,0]=Rg[own];rm[own,1]=0
cv2.imwrite('tx_body_base.png',cv2.cvtColor(base,cv2.COLOR_RGB2BGR));cv2.imwrite('tx_body_normal.png',cv2.cvtColor(nm,cv2.COLOR_RGB2BGR));np.save('body_rm.npy',rm);np.save('hair_own.npy',own)
print('done',own.sum())
if len(sys.argv)>1: np.savez('dbg.npz',PX=PX,ds=ds,ph=ph,deg=deg,s=s_,dp=dp,lil=lil,la=la,col=col,yx=np.array(np.where(m)),edge=edge,ink=ink,cr=cr)
