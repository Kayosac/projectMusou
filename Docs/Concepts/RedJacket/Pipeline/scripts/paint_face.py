import sys;sys.path.insert(0,'__WORK__')
from ras import *;import numpy as np,pickle,cv2
from scipy.spatial import cKDTree
M=pickle.load(open('mesh.pkl','rb'));H=pickle.load(open('head4.pkl','rb'));h2=pickle.load(open('head2.pkl','rb'))
S=int(sys.argv[1]) if len(sys.argv)>1 else 4096
f=M['Face'];q=np.where(f['part']=='skin')[0]
id,b,T,src=raster([f['F'][i] for i in q],[f['UV'][i] for i in q],S,ex=3)
m,P=interp(id,b,T,f['V']);P=P.astype(np.float64)
FN=np.zeros((len(q),3))
from base import fnormals,vnormals
VN=vnormals(f['V'],[f['F'][i] for i in q]);_,N=interp(id,b,T,VN)
SK=np.array([246,204,177.]);col=np.tile(SK,(len(P),1))
x=np.abs(P[:,0]);z=P[:,2];y=P[:,1]
def st(a,b,x): t=np.clip((x-a)/(b-a),0,1);return t*t*(3-2*t)
def mix(c,a): 
    global col
    col=col*(1-a[:,None])+np.array(c,float)*a[:,None]
g=lambda cx,cz,rx,rz:np.exp(-((x-cx)/rx)**2-((z-cz)/rz)**2)
front=st(-.030,-.040,y)
mix((240,150,128),front*.20*g(.0240,.8835,.0105,.0055))
mix((232,150,124),front*.22*g(0,.8824,.0042,.0034))
mix((236,178,150),front*.18*np.exp(-((z-.862)/.016)**2)*st(.02,.035,x))           # jaw warmth
# ears
ear=st(.0385,.0425,x)*st(-.023,-.018,y)*st(.873,.881,z)
rim=np.clip(N[:,0]*np.sign(P[:,0]),0,1)
mix((222,152,124),ear*.35*(1-rim)*st(.98,.85,np.abs(N[:,1])));mix((224,140,118),ear*.25*g(.055,.905,.02,.012))
# eye contour
eye=h2['eye'];NU=h2['NU'];
dense=lambda p,n=60:np.vstack([np.c_[np.linspace(a[0],c[0],n,endpoint=False),np.linspace(a[1],c[1],n,endpoint=False)] for a,c in zip(p[:-1],p[1:])])
eU=dense(eye[:NU]);eL=dense(np.vstack([eye[NU-1:],eye[:1]]))
near=(x<.05)&(z>.88)&(z<.92)&(y<-.035)
Q=np.c_[x[near],z[near]]
dU,iU=cKDTree(eU).query(Q);dL,iL=cKDTree(eL).query(Q);tU=iU/len(eU);tL=iL/len(eL)
aa=.5/S/3.55*1.2
line=lambda d,w:1-st(w-aa*.9,w+aa*.9,d)
A=np.zeros(len(x))
def put(c,a):
    A[:]=0;A[near]=a;mix(c,A)
inside=dU+dL
soft=np.exp(-(np.minimum(dU,dL)/.0030)**2);put((214,142,116),soft*.30)
put((206,136,108),np.exp(-(dU/.0052)**2)*.34*st(0,.3,tU))                                        # eyeshadow
# crease: a thin line above the lid
from numpy import interp as itp
from scipy.interpolate import splprep,splev
_t,_=splprep(np.array([[.0112,.9066],[.0145,.9098],[.0190,.9117],[.0245,.9126],[.0305,.9127],[.0350,.9122]]).T,s=0,k=3);cr=dense(np.array(splev(np.linspace(0,1,40),_t)).T,12);dC,iC=cKDTree(cr).query(Q);tC=iC/len(cr)
put((150,84,66),line(dC,.00032*np.sin(np.pi*np.clip(tC*.86+.12,0,1))**.7)*.85*st(0,.12,tC)*st(1,.72,tC))
# lid rims and lower lash line
put((40,24,28),line(np.minimum(dU,9),.00042)*.98)
wl=.00020+.00022*st(.6,.1,tL);put((58,32,34),line(dL,wl)*(.70+.30*st(.9,.4,tL)))
# nose: small shadow under the tip
_q=P[:,0]*.75+(z-.8786);mix((140,82,66),front*(.62*(P[:,0]<0)+.26*(P[:,0]>0))*np.exp(-((x-.0019)/.00075)**2-((z-.8786+.35*(x-.0019))/.0008)**2))
# lips
MW,MZ=h2['MW'],h2['MZ'];u=x/MW;ml=MZ-.0010*u**2-.0004*np.exp(-(u/.22)**2)
dz=z-ml;nm=(y<-.045)&(x<MW*1.4)&(np.abs(dz)<.006)
gU=np.sqrt(np.clip(1-u**2,0,1));
up=np.exp(-(np.clip(dz,0,None)/(.0010*gU+.0002))**2)*(dz>=0);lo=np.exp(-((np.clip(-dz,0,None)-.0003)/(.0014*gU+.0002))**2)*(dz<0)
mix((206,122,104),nm*(u<1.06)*(up*.40+lo*.58)*st(1.08,.8,u))
mix((250,205,195),nm*.30*np.exp(-((dz+.0013)/.00045)**2-(x/.0022)**2))                           # lower lip light
mix((206,138,112),nm*.42*np.exp(-((dz+.0036)/.0008)**2-(x/.0042)**2))                            # shadow under the lip
w=.00032*(1-.35*u**2);dl=np.where(u<=1,np.abs(dz),np.hypot(x-MW,dz-(-0)))
mix((70,30,32),nm*line(dl,w)*(u<1.03))
# upward facing rims inside the mouth/eyes come out dark through the lines above
base=np.zeros((S,S,3),np.float32);base[m]=col
has=m.copy()
def rect(r): x0,y0,w,h=r;return slice(int((1-y0-h)*S),int((1-y0)*S)),slice(int(x0*S),int((x0+w)*S))
# ------------------------- eye
ys,xs=rect(M['R']['eye']);n=ys.stop-ys.start;k=xs.stop-xs.start;n=min(n,k)
ss=2;g_=((np.arange(n*ss)+.5)/(n*ss)-.5)/.94;U_,V_=np.meshgrid(g_,-g_)
r=np.hypot(U_,V_)*2;th=np.arctan2(V_,U_)            # r=1 at mesh edge ; iris edge r_i
ri=2*.36*14.2/17
E=np.zeros((n*ss,n*ss,3),np.float32);sc=np.array([245,240,241.])
E[:]=sc;sh=st(.25,.85,V_*2/ri*.9)[...,None];E=E*(1-.50*sh)+np.array([150,132,142.])*.50*sh
pink=st(.80,1.0,r)[...,None];E=E*(1-.5*pink)+np.array([226,170,168.])*.5*pink
v=V_*2/ri;rr=r/ri
t=np.clip((v+1)/2,0,1)[...,None]
bot,mid,top=np.array([244,92,60.]),np.array([196,34,34.]),np.array([46,14,18.])
I=np.where(t<.30,bot+(mid-bot)*(t/.30),mid+(top-mid)*st(.32,.62,t))
rng=np.random.default_rng(2);ph=rng.uniform(0,6.28,(3,));st_=sum(np.sin(th*f_+p_)*a_ for f_,p_,a_ in((23,ph[0],.5),(41,ph[1],.35),(67,ph[2],.25)))
I=I*(1+.05*st_*st(.35,.7,rr)*st(1.0,.85,rr))[...,None]
glow=np.exp(-((v+.55)/.26)**2-((U_*2/ri)/.60)**2)*st(.38,.55,rr);I=I*(1-np.float32(.45)*glow[...,None])+np.array([255,138,92.])*.45*glow[...,None]
ring=st(.76,.93,rr)[...,None];I=I*(1-ring)+np.array([40,16,18.])*ring
pup=1-st(.33,.40,np.hypot(U_*2/ri,(V_*2/ri)*.92));I=I*(1-pup[...,None])+np.array([24,8,12.])*pup[...,None]
pr=np.exp(-((rr-.47)/.045)**2)*.35;I=I*(1-pr[...,None])+np.array([70,4,18.])*pr[...,None]
a=1-st(1-.018,1+.018,rr);E=E*(1-a[...,None])+np.clip(I,0,255)*a[...,None]
E=cv2.resize(E,(n,n),interpolation=cv2.INTER_AREA)
base[ys.start:ys.start+n,xs.start:xs.start+n]=E;has[ys.start:ys.start+n,xs.start:xs.start+n]=True
def fill(r,fn,pad=6):
    ys,xs=rect(r);H_,W_=ys.stop-ys.start,xs.stop-xs.start
    yy=(1-(np.arange(-pad,H_+pad)+.5)/H_).clip(0,1);xx=((np.arange(-pad,W_+pad)+.5)/W_).clip(0,1);X,Y=np.meshgrid(xx,yy)
    a,b_=max(ys.start-pad,0),max(xs.start-pad,0);o=fn(X,Y)[a-(ys.start-pad):,b_-(xs.start-pad):];o=o[:S-a,:S-b_]
    base[a:a+o.shape[0],b_:b_+o.shape[1]]=o;has[a:a+o.shape[0],b_:b_+o.shape[1]]=True
lerp=lambda a,b,t:np.array(a,float)*(1-t[...,None])+np.array(b,float)*t[...,None]
fill(M['R']['cavity'],lambda X,Y:np.where((Y>.965)[...,None],np.array([104,38,42.]),lerp((58,12,20),(168,58,62),Y**1.2)))
fill(M['R']['tongue'],lambda X,Y:lerp((150,50,56),(222,104,104),Y**.7)*(1-.12*np.exp(-((X-.25)/.03)**2))[...,None])
tl=lambda X:1-.10*np.exp(-((((X*8)%1)-.5)/.035)**2)
fill(M['R']['teethU'],lambda X,Y:lerp((250,247,242),(226,206,202),st(.55,1,Y))*tl(X)[...,None]);fill(M['R']['teethL'],lambda X,Y:lerp((248,245,240),(224,204,200),st(.55,1,Y))*tl(X)[...,None])
fill(M['R']['scalp'],lambda X,Y:lerp((120,34,44),(150,136,148),st(.25,.6,Y)))
for k,c in dict(lash=(24,18,22),brow=(74,56,62),hl=(255,255,255),blush=(222,92,92),silver=(206,208,214)).items():
    cx,cy=M['SWF'][k];fill((cx-.018,cy-.018,.036,.036),lambda X,Y:np.tile(np.array(c,float),X.shape+(1,)),0)
# dilate
def dilate(img,has,it):
    from scipy.ndimage import distance_transform_edt as edt
    d,(iy,ix)=edt(~has,return_distances=True,return_indices=True)
    return img[iy,ix]
base=dilate(base,has,0)
cv2.imwrite('tx_face_base.png',cv2.cvtColor(np.clip(base+.5,0,255).astype(np.uint8),cv2.COLOR_RGB2BGR))
np.save('face_has.npy',has)
# roughness / metallic
ro=np.full((S,S),.58,np.float32);me=np.zeros((S,S),np.float32)
def sr(r,v,mt=0):
    ys,xs=rect(r);ro[ys,xs]=v;me[ys,xs]=mt
sr(M['R']['eye'],.18);sr(M['R']['cavity'],.45);sr(M['R']['tongue'],.32);sr(M['R']['teethU'],.25);sr(M['R']['teethL'],.25);sr(M['R']['scalp'],.75)
for k,(v,mt) in dict(lash=(.8,0),brow=(.8,0),hl=(.3,0),blush=(.7,0),silver=(.28,1)).items(): cx,cy=M['SWF'][k];sr((cx-.018,cy-.018,.036,.036),v,mt)
rr_=ro[m];lip=(nm*(u<1.05)*np.clip(up+lo,0,1));rr_=rr_*(1-lip*.35);ro[m]=rr_
np.save('face_rm.npy',np.stack([ro,me],-1))
