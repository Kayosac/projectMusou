"""hair is painted from the growth field (hfield.npz): one colour, shade, strokes, partings and light follow the strands, not the UV islands"""
import sys;sys.path.insert(0,'__WORK__')
from ras import *;import numpy as np,cv2,pickle,gc
from scipy import ndimage as ni
from scipy.spatial import cKDTree
S=4096;D=np.load('hfield.npz');V,T,TU,TI,s,cs,sn,br,vn,notch=[D[k] for k in('V','T','TU','TI','s','cs','sn','br','vn','notch')];n=len(V)
def st(a,b,x): t=np.clip((x-a)/(b-a),0,1).astype(np.float32);return t*t*(3-2*t)
P=V[T];N=np.cross(P[:,1]-P[:,0],P[:,2]-P[:,0]);A2=np.linalg.norm(N,axis=1);Nu=N/np.maximum(A2,1e-13)[:,None]
G=np.stack([np.cross(Nu,P[:,2]-P[:,1]),np.cross(Nu,P[:,0]-P[:,2]),np.cross(Nu,P[:,1]-P[:,0])],1)/np.maximum(A2,1e-9)[:,None,None]
gc_=np.einsum('ti,tid->td',cs[T],G);gs_=np.einsum('ti,tid->td',sn[T],G);rr=np.hypot(cs,sn)[T].mean(1);ga=np.sqrt((gc_**2).sum(1)+(gs_**2).sum(1))/np.maximum(rr,.05)
va=np.zeros(n);w=np.zeros(n)
for i in range(3): np.add.at(va,T[:,i],np.log(ga+2)*A2);np.add.at(w,T[:,i],A2)
va/=np.maximum(w,1e-15);from scipy.sparse import coo_matrix
Ad=coo_matrix((np.ones(3*len(T)),(T.ravel(),np.roll(T,1,1).ravel())),(n,n)).tocsr();Ad=Ad+Ad.T;dg=np.asarray(Ad.sum(1)).ravel()
for _ in range(40): va=.5*va+.5*(Ad@va)/dg
id,b,TT,src=raster([tuple(t) for t in T],list(TU),S,ex=0);m=id>=0
def I(A): return interp(id,b,TT,A)[1].astype(np.float32)
s_=I(s)[:,0];an=np.arctan2(I(sn)[:,0],I(cs)[:,0]);la=I(va)[:,0];PX=I(V);NX=I(vn);NX/=np.maximum(np.linalg.norm(NX,axis=1,keepdims=True),1e-6);ii=TI[src[id[m]]]
inner=np.isin(ii,[145]);print('hair texels',m.sum())
def table(k,seed):
    r=np.random.default_rng(seed*97+k);t=r.normal(size=(2**k,40)).astype(np.float32);t=ni.gaussian_filter1d(t,.8,axis=0,mode='wrap');t=ni.gaussian_filter1d(t,1.1,axis=1,mode='wrap');return t/t.std()
def strokes(lam,seed,ls):
    lv=np.log2(2*np.pi/(lam*np.exp(la)));lv=np.clip(lv,2,13.99);k0=np.floor(lv).astype(int);fr=lv-k0;o=np.zeros(len(la),np.float32)
    for k in range(k0.min(),k0.max()+2):
        w=np.where(k0==k,1-fr,0)+np.where(k0==k-1,fr,0);q=w>0
        if not q.any(): continue
        t=table(k,seed);u=(an[q]/(2*np.pi)%1)*2**k;v=(s_[q]/ls)%40;o[q]+=(w[q]*ni.map_coordinates(t,[u,v],order=1,mode='grid-wrap')).astype(np.float32)
    return o
fine=strokes(.0011,1,.060);mid=strokes(.0036,2,.055);big=strokes(.0110,3,.075);tone=np.clip(.40*fine+.60*mid+.60*big,-2.2,2.2)
# ---- creases of the sculpt
M=pickle.load(open('mesh.pkl','rb'))['Hair'];HF=[M['F'][i] for i in range(len(M['F'])) if M['part'][i].isdigit()];HV=M['V']
from base import fnormals
from collections import defaultdict
FN=fnormals(HV,HF);FU=FN/np.maximum(np.linalg.norm(FN,axis=1,keepdims=True),1e-15);FC=np.array([HV[list(f)].mean(0) for f in HF]);ed=defaultdict(list)
for i,f in enumerate(HF):
    for a,b_ in zip(f,f[1:]+f[:1]): ed[(min(a,b_),max(a,b_))].append(i)
cp=[];cw=[];cl=[]
for (a,b_),l in ed.items():
    if len(l)!=2: continue
    i,j=l;ang=np.degrees(np.arccos(np.clip(FU[i]@FU[j],-1,1)))
    if (FC[j]-FC[i])@FU[i]>0 and ang>12:
        for t in np.linspace(0,1,12): cp.append(HV[a]*(1-t)+HV[b_]*t);cw.append(min(1,(ang-12)/24));cl.append(np.linalg.norm(HV[a]-HV[b_])/12)
cp=np.array(cp);cw=np.array(cw);cl=np.array(cl);kt=cKDTree(cp);tau=.0045
W_=np.array([sum(cw[j]*cl[j]*np.exp(-((cp[j]-cp[i])**2).sum(1)/tau**2))/(tau*1.7725) if len(j) else 0 for i,j in enumerate(kt.query_ball_point(cp,2.2*tau))]);W_=np.clip(W_*1.05-.28,0,.75)/.75
dd,jj=kt.query(PX,distance_upper_bound=.004,workers=2);ok=np.isfinite(dd);cr=np.zeros(len(s_),np.float32);cr[ok]=W_[jj[ok]]**1.3*np.exp(-(dd[ok]/(.0004+.0006*W_[jj[ok]]))**2)
# ---- partings: from every notch between two tips up towards the crown, and free ones on the smooth back
ink=np.zeros(len(s_),np.float32);halo=ink.copy()
def part(a0,s0,s1,wd,al,sel=None):
    d=np.abs((an-a0+np.pi)%(2*np.pi)-np.pi)/np.exp(la);t=np.clip((s_-s0)/(s1-s0),0,1);sh=np.maximum(np.sin(np.pi*t),0);wt=wd*sh**.6*(.3+.7*t);w1=np.maximum(wt,.00034);q=(s_>s0)&(s_<s1)&~inner
    if sel is not None: q&=sel
    global ink,halo
    i_=np.where(q,np.clip(wt/.00034,0,1)*(1-st(w1*.4,w1*1.3,d)),0)*al;h_=np.where(q,np.exp(-(d/.0042)**2)*sh**.8*(.3+.7*t),0)*al;ink=np.maximum(ink,i_);halo=np.maximum(halo,h_)
rng=np.random.default_rng(7);avn=np.arctan2(sn,cs)
fringe=(PX[:,1]<-.050)&(PX[:,2]>.84);ns=0
for v in notch:
    if TI[np.where((T==v).any(1))[0][0]]==145: continue
    if s[v]>.3: part(avn[v],s[v]-rng.uniform(.16,.34),s[v]+.004,.00075,.80,~fringe);ns+=1
    elif s[v]<.2: part(avn[v],s[v]-rng.uniform(.030,.062),s[v]+.003,.00042,.85,fringe);ns+=1
for a0 in np.linspace(-np.pi,np.pi,34,endpoint=False):
    a1=a0+rng.uniform(-.07,.07);s0=rng.uniform(.05,.36);part(a1,s0,s0+rng.uniform(.14,.30),.00050,rng.uniform(.35,.65),~fringe)
for a0 in np.radians([-52,-41,-31,-20,-12,-5,4,11,19,30,43,54]): part(a0+rng.uniform(-.03,.03),rng.uniform(.020,.045),rng.uniform(.078,.098),.00034,.55,fringe)
print('creases',len(cp),'notches',ns)
# ---- colour, from the concept
LI=np.array([216,195,187.],np.float32);LS=np.array([172,149,143.],np.float32);LH=np.array([250,228,212.],np.float32);LK=np.array([134,108,102.],np.float32);IN=np.array([176,154,148.],np.float32)
ao=cv2.resize(cv2.imread('ao_body.png',0),(S,S),interpolation=cv2.INTER_CUBIC)[m].astype(np.float32)/255;occ=1-np.clip(ao/.92,0,1)
shade=np.clip(.55*occ**1.15+.34*halo+.13*np.clip(-tone,0,2)*st(.03,.08,s_),0,1)
c=LI*(1-shade[:,None])+LS*shade[:,None];c=c*(1+.020*tone*st(.02,.06,s_))[:,None]
# light: a warm band round the head, jagged along the strands, and faint glints lower on the long hair
def band(z0,half,amt):
    global c
    zc=z0+half*.55*np.clip(big,-1.5,1.5);up_=half*(.8+.8*np.clip(mid,-1.,1.6)+.4*np.clip(fine,-1.5,1.5));hb=st(zc-up_-half*.6,zc-up_+half*.1,PX[:,2])*(1-st(zc+.6*up_-half*.1,zc+.6*up_+half*.5,PX[:,2]))*st(-.4,.6,big+.8)
    hb=hb*(1-st(.05,.40,occ))*(1-np.maximum(ink,cr))*(~inner)*(up_>0);c=c*(1-amt*hb[:,None])+LH*amt*hb[:,None]
band(.9245,.0085,.62);band(.735,.016,.26);band(.565,.018,.20)
k=np.clip(np.maximum(ink*.60,cr*.62),0,1)[:,None];c=c*(1-k)+LK*k
tipd=st(.10,.0,np.maximum(0,.733-s_))*(PX[:,2]<.5);c=c*(1-.10*tipd[:,None]*np.array([1,1.25,1.1],np.float32))
_inb=st(.47,.37,PX[:,2])[:,None];c=np.where(inner[:,None],(IN*(1-_inb)+LI*.97*_inb)*(1-.35*occ[:,None])*(1+.02*tone)[:,None],c).clip(0,255)
fz=1-.45*fringe;hgt=.24*fine*st(.03,.07,s_)*fz+.34*mid*st(.03,.08,s_)*fz-2.6*ink-1.2*cr
base=cv2.cvtColor(cv2.imread('tx_body_base.png'),cv2.COLOR_BGR2RGB);nm=cv2.cvtColor(cv2.imread('tx_body_normal.png'),cv2.COLOR_BGR2RGB);rm=np.load('body_rm.npy');mat=np.load('body_mat.npy')
# the cowlick has its own way: along its length
fa=M['F'];q=[i for i in range(len(fa)) if M['part'][i]=='32'];ida,ba,Ta,sa=raster([fa[i] for i in q],[M['UV'][i] for i in q],S,ex=0);ma=ida>=0;_,pa=interp(ida,ba,Ta,HV);_,na=interp(ida,ba,Ta,__import__('base').vnormals(HV,[fa[i] for i in q]))
t=np.clip((pa[:,2]-.955)/.04,0,1);ca=LI*(1-.0*t[:,None]);sh=st(.2,-.7,na[:,2])*.55;ca=ca*(1-sh[:,None])+LS*sh[:,None];gl=st(.55,.95,na[:,2])*.35;ca=ca*(1-gl[:,None])+LH*gl[:,None]
allm=m|ma;C=np.zeros((S,S,3),np.float32);C[m]=c;C[ma]=ca;H=np.zeros((S,S),np.float32);H[m]=hgt
iy,ix=ni.distance_transform_edt(~allm,return_distances=False,return_indices=True);C=C[iy,ix];H=cv2.GaussianBlur(H[iy,ix],(0,0),1.5)
nx,ny=-cv2.Sobel(H,cv2.CV_32F,1,0,ksize=3)/8,cv2.Sobel(H,cv2.CV_32F,0,1,ksize=3)/8;ln=np.sqrt(nx*nx+ny*ny+1);NN=np.stack([nx/ln,ny/ln,1/ln],-1)
Rg=np.full((S,S),.50,np.float32);Rg[m]=.50-.03*np.clip(tone,-1,1);Rg=Rg[iy,ix]
other=(mat>0)&(mat!=7)&~allm;d_h=ni.distance_transform_edt(~allm);d_o=ni.distance_transform_edt(~other);own=allm|((d_h<d_o)&(d_h<28)&~other)
base[own]=(C[own]+.5).clip(0,255).astype(np.uint8);nm[own]=((NN[own]*.5+.5)*255+.5).clip(0,255).astype(np.uint8);rm[own,0]=Rg[own];rm[own,1]=0
cv2.imwrite('tx_body_base.png',cv2.cvtColor(base,cv2.COLOR_RGB2BGR));cv2.imwrite('tx_body_normal.png',cv2.cvtColor(nm,cv2.COLOR_RGB2BGR));np.save('body_rm.npy',rm);np.save('hair_own.npy',own);print('done',own.sum())
