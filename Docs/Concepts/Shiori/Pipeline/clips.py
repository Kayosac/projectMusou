"""Shiori's clips: every clip is a function frame -> pose + face. 30 fps, 120 frames, all loop"""
import sys;sys.path.insert(0,'__WORK__')
import numpy as np,pickle
from motion import *
from scipy.interpolate import PchipInterpolator as PC
N=120
def K_(keys,t,loop=True):
    """smooth keys {frame: value or vector}; loops"""
    f=np.array(sorted(keys),float);v=np.array([np.atleast_1d(keys[int(k)]) for k in f],float)
    if loop: f=np.r_[f[-1]-N,f,f[0]+N] if len(f)>1 else np.r_[f[0]-N,f[0],f[0]+N];v=np.vstack([v[-1:],v,v[:1]])
    # ease between keys: hold tangents flat
    r=PC(f,v,axis=0)(t%N if loop else t);return r if len(r)>1 else float(r[0])
S1=lambda t,per,ph=0.:np.sin(2*np.pi*(t/per+ph))
def bend(p=0,r=0,y=0): return rot(Z,y)@rot(X,p)@rot(Y,r)
def body(sp=(0,0,0),hd=(0,0,0),hip=(0,0,0),sh=(0,0),br=0.):
    a=np.array(sp,float)/3;h=np.array(hd,float);T={'Hips':bend(*hip),'Spine':bend(*a),'Spine1':bend(a[0]+br*.4,a[1],a[2]),'Spine2':bend(a[0]-br*.9,a[1],a[2]),'Neck':bend(*(h*.38)),'Head':bend(*(h*.62)),'LeftShoulder':rot(Y,-sh[0]),'RightShoulder':rot(Y,sh[1])};return T
FT={'Left':(.0315,-.0270,.056),'Right':(-.0315,-.0270,.056)}
def feet(l=(0,0,0),r=(0,0,0),lp=(0,0),rp=(0,0)): return {'Left':(np.array(FT['Left'])+l,*lp),'Right':(np.array(FT['Right'])+r,*rp)}
def blink(t,at): return max([float(np.interp(t,[a-2,a,a+1,a+4],[0,1,1,0])) for a in at]+[0])
B2=lambda n,v:{n+'_L':v,n+'_R':v}
CL=dict(L=dict(pos=(.0300,-.1185,.6330),f=(-.74,-.26,-.55),p=(-.25,.95,0),rel='Spine1',pole=(.85,.25,-.5)),R=dict(pos=(-.0300,-.1265,.6290),f=(.74,-.26,-.55),p=(.25,.95,0),rel='Spine1',pole=(-.85,.25,-.5)))
def mixh(a,b,w):
    o={}
    for k in('pos','f','p','pole'): o[k]=np.array(a[k],float)*(1-w)+np.array(b[k],float)*w
    o['rel']=a.get('rel','Spine1');return o
def idle(t):
    br=S1(t,60)*1.0;w=S1(t,120,.1);h=(4+1.2*S1(t,60,-.08)+K_({0:0,50:0,66:3,88:3,104:0},t),K_({0:3,30:3,58:-3,95:-3},t),K_({0:4,34:4,54:-9,92:-9,112:3},t))
    e=(K_({0:0,36:0,42:-7,88:-7,96:4,116:0},t),K_({0:0,60:-2,90:-2,104:0},t));fi=4*S1(t,60,.2)+3*S1(t,40)
    P=dict(turn=body((1+.4*br,1.0*w,1.2*w),h,(0,-1.0*w,0),(.9*br+1.,.9*br+1.),br),root=(.0050*w,0,-.0012-.0008*br),feet=feet(),hands={'Left':CL['L'],'Right':CL['R']},curl={'Left':{'*':24+fi,'Thumb':14},'Right':{'*':20-fi,'Thumb':12}},eyes=e)
    F={**B2('Blink',blink(t,[22,78,84])),'Mouth_Smile':K_({0:.12,40:.12,66:.35,96:.12},t),**B2('BrowUp',.12*(1+S1(t,120)))};return P,F,{}
def say(t,seq,t0,step=4.):
    F={};k=(t-t0)/step;i=int(np.floor(k));f=k-i
    for j,w in((i,1-f),(i+1,f)):
        if 0<=j<len(seq) and seq[j]!='.': n='Mouth_'+seq[j];F[n]=F.get(n,0)+.78*w
    return F
HS=dict(R=dict(pos=(-.0990,-.0640,.8020),f=(.18,-.02,1),p=(1,.12,-.1),rel='Head',pole=(-.75,-.1,-1)),L=dict(pos=(.0290,-.1240,.7010),f=(-.80,-.10,.42),p=(-.15,1,.05),rel='Spine2',pole=(.8,.2,-.8)))
def talk(t):
    br=S1(t,40)*.8;n=K_({0:0,14:4,22:-1,36:3,46:-1,62:5,74:0,92:3,104:0},t);w=S1(t,120)
    P=dict(turn=body((5+.4*br,1.5*w,-4),(5+n,-5+2*w,-9+K_({0:0,40:0,56:12,84:12,100:0},t)),(0,0,0),(1.5,4),br),root=(.004*w,0,-.002),feet=feet((.004,-.010,0),(-.002,.010,0),(0,6),(0,-6)),hands={'Right':HS['R'],'Left':dict(HS['L'],pos=np.array(HS['L']['pos'])+[0,-.004*max(S1(t,30),0),.007*S1(t,30)])},curl={'Right':{'*':16,'Index':5,'Thumb':8},'Left':{'*':34+5*S1(t,30),'Thumb':18}},eyes=(K_({0:-4,40:-4,54:5,84:5,100:-4},t),K_({0:-3,54:0,92:-4},t)))
    F={**say(t,list('AIEOAIUEAO..'),6),**B2('Blink',blink(t,[4,57,108])),**B2('BrowUp',K_({0:.1,14:.5,30:.1,60:.5,80:.2},t)),'BrowSad':.45}
    for k,v in say(t,list('OAEIAUOAI..'),66).items(): F[k]=F.get(k,0)+v
    return P,F,{}
def walk(t):
    per=40.;ph=t/per;st_=.078;L={}
    def ft(q,sx):
        q=q%1
        if q<.58: u=q/.58;y=-st_+2*st_*u;z=.0;pit=float(np.interp(u,[0,.14,.62,1],[-13,0,0,26]));lift=.018*np.interp(u,[.62,1],[0,1])**1.6
        else: u=(q-.58)/.42;s=u*u*(3-2*u);y=st_-2*st_*s;z=.030*np.sin(np.pi*u)**.9+.018*(1-u)**2;pit=float(np.interp(u,[0,.35,.8,1],[26,20,-9,-13]));lift=0
        return (0,y,z+lift),(pit,0)
    a,ap=ft(ph,1);b,bp=ft(ph+.5,-1);c=np.cos(4*np.pi*(ph-.07));s=np.sin(2*np.pi*(ph+.02))
    P=dict(turn=body((3.0,-1.6*s,-3.5*np.cos(2*np.pi*ph)),(3+1.0*c,1.6*s,2.8*np.cos(2*np.pi*ph)),(1.0,2.0*s,3.6*np.cos(2*np.pi*ph)),(0,0),.4*c),root=(.0085*s,0,-.0125-.0062*c),feet={'Left':(np.array(FT['Left'])+np.array(a)*[1,1,1]+[-.006,0,0],*ap),'Right':(np.array(FT['Right'])+np.array(b)+[.006,0,0],*bp)},hands=None,eyes=(0,-1))
    k=np.cos(2*np.pi*(ph-.04));T=P['turn']
    for sd,sg,q in(('Left',1,-k),('Right',-1,k)): T[sd+'Arm']=rot(X,-15*q-3)@rot(Y,13*sg);T[sd+'ForeArm']=rot(X,-13-9*max(-q,-.2)*-1-6*q)@rot(Y,2*sg);T[sd+'Hand']=rot(X,-4*np.cos(2*np.pi*(ph-.12))*sg)
    P['curl']={'Left':{'*':14,'Thumb':8},'Right':{'*':14,'Thumb':8}}
    return P,{**B2('Blink',blink(t,[31,97])),'Mouth_Smile':.25},dict(wind=(0,2.2,0))
WV=dict(pos=(-.1080,-.1080,.7700),f=(-.12,-.10,1),p=(.10,-1,-.05),rel='Spine2',pole=(-.7,.1,-1))
def greet(t):
    w=K_({0:0,8:0,24:1,58:1,72:0},t);wv=np.sin(2*np.pi*(t-24)/12)*K_({0:0,22:0,28:1,52:1,60:0},t);bow=K_({0:0,70:0,84:1,98:1,114:0},t);br=S1(t,60)*.8
    hR=mixh(CL['R'],WV,w);hR['f']=rot(Y,-20*wv)@np.array(hR['f']);hR['pos']=hR['pos']+np.array([-.010*wv,0,0])+np.array([0,-.03,0])*np.sin(np.pi*w)
    P=dict(turn=body((1+20*bow,-2*w,0),(3-1*w+14*bow,-8*w,-4*w),(8*bow,0,0),(1,1+4*w),br),root=(0,.012*bow,-.001-.004*bow),feet=feet(),hands={'Left':CL['L'],'Right':hR},curl={'Left':{'*':24,'Thumb':14},'Right':{'*':20*(1-w)+4*w,'Thumb':12-6*w}},eyes=(0,-4*bow))
    j=K_({0:0,22:0,30:1,56:1,64:0},t);F={**B2('EyeJoy',j),'Mouth_Smile':.9*j+.35*(1-j),**B2('Blink',max(blink(t,[12]),K_({0:0,74:0,82:1,100:1,108:0},t))),'Blush':1.*(j>.4),**B2('BrowUp',.5*j)};return P,F,{}
def twirl(t):
    y=K_({0:0,12:13,20:0,64:-360,71:-364,82:-360,119:-360},t,False);om=K_({0:0,18:0,34:1,58:.8,72:0},t);a=K_({0:0,10:0,26:1,62:1,86:0},t);up=K_({0:0,12:-.020,22:.0,34:.012,57:.012,68:-.012,80:0},t)
    AL=dict(pos=(.170,-.085,.640),f=(.80,-.25,-.35),p=(-.35,-.1,-1),rel='Spine1',pole=(.4,.6,-.6));AR=dict(pos=(-.170,-.085,.640),f=(-.80,-.25,-.35),p=(.35,-.1,-1),rel='Spine1',pole=(-.4,.6,-.6))
    st_=K_({0:0,20:0,30:1,50:1,60:0},t);P=dict(turn=body((-3*om,0,-8*om),(2-6*om,-5*om,-16*om),(0,0,0),(2*a,2*a),S1(t,60)*.8*(1-a)),root=(0,0,up),yaw=y,hands={'Left':mixh(CL['L'],AL,a),'Right':mixh(CL['R'],AR,a)},curl={'Left':{'*':24-14*a,'Thumb':12},'Right':{'*':20-10*a,'Thumb':12}},eyes=(0,0))
    RY=rot(Z,y);f={}
    for sd,sg in(('Left',1),('Right',-1)):
        p=RY@np.array([.024*sg,-.030+.018*sg*om,0]);f[sd]=((p[0],p[1],.056+max(up,0)+.020*om),30*om,0)
    P['feet']=f;j=K_({0:0,22:0,34:1,84:1,100:0},t);F={**B2('EyeJoy',j),'Mouth_Smile':.3+.6*j,**B2('Blink',blink(t,[8,110])),'Blush':1.*(j>.5)};return P,F,{}
WL=dict(pos=(.0330,-.1160,.7200),f=(-.55,.05,.80),p=(-.35,1,.1),rel='Spine2',pole=(.75,-.1,-1));WR=dict(pos=(-.0330,-.1230,.7120),f=(.58,.05,.78),p=(.35,1,.1),rel='Spine2',pole=(-.75,-.1,-1))
def worry(t):
    w=K_({0:0,10:0,28:1,88:1,108:0},t);dn=K_({0:0,14:0,34:1,62:1,76:.15,92:.15,108:0},t);br=S1(t,40)*1.1;tr=.4*S1(t,5)*dn
    P=dict(turn=body((3+9*dn+.4*br+tr,0,3*w),(4+17*dn-5*(w-dn)*(w>dn),4*w,7*w),(0,0,0),(1+7*w,1+7*w),br),root=(0,.004*dn,-.002-.006*w),feet=feet((-.010*w,0,0),(.010*w,0,0),(0,-7*w),(0,7*w)),hands={'Left':mixh(CL['L'],WL,w),'Right':mixh(CL['R'],WR,w)},curl={'Left':{'*':24+34*w,'Thumb':14+18*w},'Right':{'*':20+42*w,'Thumb':12+20*w}},eyes=(-3*w,-6*dn+3*(w-dn)))
    F={'BrowSad':.95*w+.0,**B2('Blink',max(blink(t,[84]),K_({0:0,18:0,34:.92,60:.92,70:0},t))),**B2('EyeHalf',.35*(1-dn)*w),'Mouth_Frown':.8*w,'Mouth_Pout':.25*w};return P,F,{}
PT=dict(pos=(.2700,-.1500,.7960),f=(.86,-.48,.14),p=(.10,-.10,-1),rel='Spine1',pole=(.2,.5,-1))
def point(t):
    w=K_({0:0,8:0,20:1.05,26:1,84:1,102:0},t);r=K_({0:0,4:0,18:1,90:1,108:0},t);br=S1(t,40)*.8;q=K_({0:0,44:0,50:.6,58:0,66:.6,74:0},t);hs=mixh(dict(CL['R'],rel='Head',pos=np.array(CL['R']['pos'])),dict(HS['R'],rel='Head'),r)
    P=dict(turn=body((2+5*w+.3*br,2*w,8*w),(1+3*q*3-1*w,-3*w,K_({0:0,8:0,22:24,40:24,52:-6,84:-6,100:0},t)),(0,0,6*w),(1+7*w,1+3*r),br),root=(.010*w,-.022*w,-.002-.006*w),feet=feet((.006*w,-.050*w,0),(-.004*w,.018*w,0),(0,10*w),(0,-8*w)),hands={'Left':mixh(CL['L'],PT,w),'Right':hs},curl={'Left':{'*':24+44*w,'Index':24-22*w,'Thumb':14+22*w},'Right':{'*':20-4*r,'Index':20-14*r,'Thumb':12}},eyes=(K_({0:0,8:0,18:9,40:7,50:-3,84:-3,100:0},t),0))
    F={**say(t,list('IEOAEA.'),28),**B2('EyeAngry',.35*w),'BrowAngry':.55*w,**B2('Blink',blink(t,[6,64,106])),**B2('LidLowerUp',.15*w)}
    for k,v in say(t,list('AOIEA.'),62).items(): F[k]=F.get(k,0)+v
    return P,F,{}
CLIPS=dict(Idle=idle,Talk=talk,Walk=walk,Greet=greet,Twirl=twirl,Worry=worry,Point=point)
def bake(name,pre=1):
    f=CLIPS[name];P=[f(t) for t in range(N)];W=[solve(**{k:v for k,v in p.items() if v is not None}) for p,_,_ in P];sw=Sway();a=sw.run(W[0],W[0],True)
    for _ in range(30): sw.run(W[0],W[0],wind=P[0][2].get('wind',(0,0,0)))
    out=[None]*N
    for r in range(pre+1):
        for t in range(N):
            w0=W[t-1] if t else W[-1];s=sw.run(w0,W[t],wind=P[t][2].get('wind',(0,0,0)))
            if r==pre: q=dict(W[t]);q.update(s);out[t]=q
    return out,[p[1] for p in P]
if __name__=='__main__':
    import time
    for n in sys.argv[1:] or CLIPS: t=time.time();o,f=bake(n);pickle.dump((o,f),open(f'clip_{n}.pkl','wb'));print(n,round(time.time()-t,1),flush=True)
