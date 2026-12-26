"""Shiori: poses, two-bone IK and cloth/hair sway in numpy. character space, unit height: X her left, -Y forward, Z up"""
import numpy as np,pickle
R_=pickle.load(open('__WORK__/rig.pkl','rb'));J=R_['J'];PAR=R_['PAR'];CHN=[(n,k) for n,k in R_['chains']]
BONES=[b for b in J if not b.endswith('_end') and b!='HeadTop_End'];ORDER=[];todo=['Hips']
while todo: b=todo.pop(0);ORDER.append(b);todo+=[c for c in BONES if PAR.get(c)==b]
BODY=[b for b in ORDER if not b.startswith(('Skirt','Hair','Sleeve'))]
nrm=lambda v:np.asarray(v,float)/max(np.linalg.norm(v),1e-12)
X,Y,Z=np.eye(3)
def rot(ax,deg):
    a=nrm(ax);t=np.radians(deg);K=np.array([[0,-a[2],a[1]],[a[2],0,-a[0]],[-a[1],a[0],0]]);return np.eye(3)+np.sin(t)*K+(1-np.cos(t))*K@K
def fromto(a,b):
    a,b=nrm(a),nrm(b);c=a@b;v=np.cross(a,b)
    if c<-.99999: p=np.cross(a,[1,0,0]);p=p if np.linalg.norm(p)>.1 else np.cross(a,[0,1,0]);return rot(p,180)
    K=np.array([[0,-v[2],v[1]],[v[2],0,-v[0]],[-v[1],v[0],0]]);return np.eye(3)+K+K@K/(1+c)
def frame2(f,p): f=nrm(f);p=np.asarray(p,float);p=nrm(p-f*(p@f));return np.stack([f,p,np.cross(f,p)],1)
HF={};
for s,sg in(('Left',1),('Right',-1)):
    f0=nrm(J[s+'HandMiddle1']-J[s+'Hand']);ac=J[s+'HandIndex1']-J[s+'HandPinky1'];p0=np.cross(f0,ac);p0=nrm(p0-f0*(p0@f0));p0=p0 if p0[0]*sg<0 else -p0;HF[s]=(f0,p0)
def twist_of(R,ax):
    """angle of R about ax"""
    ax=nrm(ax);u=nrm(np.cross(ax,[.3,.5,.8]));w=R@u;w=nrm(w-ax*(w@ax));return np.degrees(np.arctan2(np.cross(u,w)@ax,u@w))
def solve(turn=None,root=(0,0,0),yaw=0.,feet=None,hands=None,curl=None,eyes=(0,0)):
    """turn: bone -> 3x3 local rotation (in rest axes of the character). feet: side -> (ankle pos, pitch deg, yaw deg). hands: side -> dict(pos,f,p,pole)"""
    turn=turn or {};W={};RY=rot(Z,yaw)
    def put(b,R=None,at=None):
        p=PAR.get(b)
        if p is None: W[b]=((RY@turn.get(b,np.eye(3))) if R is None else R,(RY@(J[b])+np.asarray(root,float)) if at is None else at);return
        Rp,Pp=W[p];W[b]=(Rp@turn.get(b,np.eye(3)) if R is None else R,Pp+Rp@(J[b]-J[p]))
    done=set()
    for b in BODY:
        if b in done: continue
        s='Left' if b.startswith('Left') else 'Right'
        if feet and b==s+'UpLeg' and s in feet:
            tg,pit,fy=feet[s];tg=np.asarray(tg,float);put(b);R0,A=W[b];l1=np.linalg.norm(J[s+'Leg']-J[b]);l2=np.linalg.norm(J[s+'Foot']-J[s+'Leg']);d=tg-A;L=min(np.linalg.norm(d),(l1+l2)*.9985);d=nrm(d);pole=RY@rot(Z,fy*.7)@np.array([0,-1.,0]);pole=nrm(pole-d*(pole@d))
            c=(l1*l1+L*L-l2*l2)/(2*l1*L);k=A+d*l1*c+pole*l1*np.sqrt(max(0,1-c*c));e=A+d*L
            H=W['Hips'][0];r1=fromto(H@nrm(J[s+'Leg']-J[b]),k-A)@H;W[b]=(r1,A);r2=fromto(r1@nrm(J[s+'Foot']-J[s+'Leg']),e-k)@r1;W[s+'Leg']=(r2,k);RF=RY@rot(Z,fy)@rot(X,pit);W[s+'Foot']=(RF,e);W[s+'ToeBase']=(RY@rot(Z,fy)@rot(X,min(pit,0)*1. if pit<0 else pit*.15),e+RF@(J[s+'ToeBase']-J[s+'Foot']));done|={b,s+'Leg',s+'Foot',s+'ToeBase'};continue
        if hands and b==s+'Arm' and s in hands:
            h=dict(hands[s])
            if 'rel' in h:
                Rq,Pq=W[h['rel']];h['pos']=Pq+Rq@(np.asarray(h['pos'],float)-J[h['rel']])
                for q_ in('f','p','pole'):
                    if q_ in h: h[q_]=Rq@np.asarray(h[q_],float)
            put(b);R0,A=W[b];tg=np.asarray(h['pos'],float);l1=np.linalg.norm(J[s+'ForeArm']-J[b]);l2=np.linalg.norm(J[s+'Hand']-J[s+'ForeArm']);d=tg-A;L=min(np.linalg.norm(d),(l1+l2)*.997);d=nrm(d);sg=1 if s=='Left' else -1;pole=np.asarray(h.get('pole',(.8*sg,.35,-.6)),float);pole=nrm(pole-d*(pole@d))
            c=(l1*l1+L*L-l2*l2)/(2*l1*L);k=A+d*l1*c+pole*l1*np.sqrt(max(0,1-c*c));e=A+d*L;P0=W[s+'Shoulder'][0];r1=fromto(P0@nrm(J[s+'ForeArm']-J[b]),k-A)@P0;W[b]=(r1,A)
            r2=fromto(r1@nrm(J[s+'Hand']-J[s+'ForeArm']),e-k)@r1;f0,p0=HF[s];RH=frame2(h['f'],h['p'])@frame2(f0,p0).T if 'f' in h else r2;ax=nrm(e-k);tw=twist_of(RH@r2.T,ax);tw=(tw+180)%360-180;r2=rot(ax,np.clip(tw*.55,-80,80))@r2;W[s+'ForeArm']=(r2,k);W[s+'Hand']=(RH,e);done|={b,s+'ForeArm',s+'Hand'};continue
        if 'Hand' in b and b not in(s+'Hand',) and curl and s in curl:
            n=b[len(s)+4:-1];j=int(b[-1]);f0,p0=HF[s];c=curl[s];c=c.get(n,c.get('*',12)) if isinstance(c,dict) else c
            if n=='Thumb': ax=np.cross(nrm(J[s+'HandThumb4']-J[s+'HandThumb1']),p0+.6*nrm(J[s+'HandPinky1']-J[s+'HandIndex1']));a=c*(.25 if j==1 else .5)
            else: ax=np.cross(f0,p0);a=c*(.9 if j==1 else 1.15 if j==2 else .8)
            Rp,Pp=W[PAR[b]];W[b]=(Rp@rot(ax,a),Pp+Rp@(J[b]-J[PAR[b]]));continue
        if b.endswith('Eye'):
            Rp,Pp=W['Head'];W[b]=(Rp@rot(Z,eyes[0])@rot(X,-eyes[1]),Pp+Rp@(J[b]-J['Head']));continue
        put(b)
    return W
# ---------------------------------------------------------------------------------------------------- sway
def capsule(p,a,b,r):
    """push points p (n,3) out of a capsule"""
    d=b-a;t=np.clip(((p-a)@d)/(d@d),0,1);q=a+t[:,None]*d;v=p-q;l=np.linalg.norm(v,axis=1);m=l<r
    if m.any(): p[m]=q[m]+v[m]/np.maximum(l[m],1e-6)[:,None]*r
    return p
import json
# fringe and ahoge are not physical (author): they hold the concept shape on the head and only lean a little behind a smoothed head move.
# w, z: filter of the head speed, 1/s and damping; gain: degrees per unit/s; lim: degrees per bone, never more
HOLD=dict(aho=dict(w=13.,z=.50,gain=11.,lim=2.4,part=[.6,1.,1.2]),fringe=dict(w=13.,z=.80,gain=6.,lim=1.3,part=[.7,1.]))
class Sway:
    """tips on springs: every bone wants its own rest shape (part carried by the parent, part hanging down), lags, and slides over legs, trunk and arms"""
    def __init__(s,sub=8,fps=30):
        s.sub=sub;s.h=1/(fps*sub);s.t=None;s.kind=[];s.C=[]
        for n,k in CHN:
            js=[f'{n}_{i+1}' for i in range(k)];pts=[J[j] for j in js]+[J[f'{n}_end']];s.C.append(dict(n=n,js=js,k=k,rest=[pts[i+1]-pts[i] for i in range(k)],len=[np.linalg.norm(pts[i+1]-pts[i]) for i in range(k)],root=PAR[js[0]],off=J[js[0]]-J[PAR[js[0]]]))
        G=lambda n:'back' if n.startswith('Hair_Back') else 'skirt' if n.startswith('Skirt') else 'sleeve' if n.startswith('Sleeve') else 'aho' if 'Ahoge' in n else 'fringe'
        s.P=dict(back=dict(g=[.30,.62,.82,.93,.98],k=[420,240,150,110,90],c=[26,17,12,9.5,8.5]),skirt=dict(g=[.45,.80,.93,.97],k=[520,300,190,140],c=[30,21,15,12]),sleeve=dict(g=[.10,.30],k=[640,360],c=[34,24]),aho=dict(g=[0,0,0],k=[420,260,190],c=[11,7,5.5]),fringe=dict(g=[.05,.1],k=[620,420],c=[22,16]))
        for c in s.C: c['q']=s.P[G(c['n'])];c['g']=G(c['n'])
        s.sk=[i for i,c in enumerate(s.C) if c['g']=='skirt'];s.bk=[i for i,c in enumerate(s.C) if c['g']=='back']
        zs=np.array([.143,.27,.395,.515,.628]);cy=[];rx=[];ry=[]
        for z in zs:
            p=[(J[f'{c["n"]}_{i+1}'] if i<4 else J[c['n']+'_end']) for c in s.C if c['g']=='skirt' for i in range(5)];p=np.array([q for q in p if abs(q[2]-z)<.01]);cy.append((p[:,1].min()+p[:,1].max())/2);rx.append(np.ptp(p[:,0])/2);ry.append(np.ptp(p[:,1])/2)
        s.zs,s.cy,s.rx,s.ry=zs,np.array(cy),np.array(rx),np.array(ry)
    def goal(s,c,i,Rp,RY,way0):
        g=c['q']['g'][i];d=nrm((1-g)*(Rp@c['rest'][i])+g*(RY@c['rest'][i]));return d
    def run(s,W0,W1,first=False,wind=(0,0,0),spin=1.):
        """advance from body pose W0 to W1; returns chain bones (R,P)"""
        steps=s.sub if not first else 1;out={}
        for n in range(1,steps+1):
            f=n/steps
            def at(b):
                R0,P0=W0[b];R1,P1=W1[b];M=R0*(1-f)+R1*f;U,_,Vt=np.linalg.svd(M);return U@Vt,P0*(1-f)+P1*f
            need={c['root'] for c in s.C}|{'Hips','Spine1','Spine2','Neck','LeftUpLeg','RightUpLeg','LeftLeg','RightLeg','LeftFoot','RightFoot','LeftArm','RightArm','LeftForeArm','RightForeArm','LeftHand','RightHand'};B={b:at(b) for b in need}
            RH=B['Hips'][0];fw=RH@np.array([0,-1.,0]);RY=rot(Z,np.degrees(np.arctan2(fw[0],-fw[1])));RHd=B['Head'][0];fh=RHd@np.array([0,-1.,0]);RYh=rot(Z,np.degrees(np.arctan2(fh[0],-fh[1])))
            if s.t is None or first:
                s.t=[];s.v=[]
                for c in s.C:
                    R,P=B[c['root']];p=P+R@c['off'];T=[]
                    for i in range(c['k']):
                        d=s.goal(c,i,R,RY if c['g'] in('skirt',) else RYh if c['g'] in('back','aho','fringe') else RY if c['g']!='sleeve' else R,None);R=fromto(R@c['rest'][i],d)@R;p=p+d*c['len'][i];T.append(p)
                    s.t.append(np.array(T));s.v.append(np.zeros((c['k'],3)))
            cap_leg=[(B[a+'UpLeg'][1]+np.array([0,0,-.02]),B[a+'Leg'][1],.043) for a in('Left','Right')]+[(B[a+'Leg'][1],B[a+'Foot'][1],.036) for a in('Left','Right')]
            cap_arm=[(B[a+'Arm'][1],B[a+'ForeArm'][1],.031) for a in('Left','Right')]+[(B[a+'ForeArm'][1],B[a+'Hand'][1],.050) for a in('Left','Right')]
            trunk=[(B['Hips'][1],B['Spine2'][1]+B['Spine2'][0]@np.array([0,0,.03]),.058),(B['Spine2'][1]+B['Spine2'][0]@np.array([.035,0,.045]),B['Spine2'][1]+B['Spine2'][0]@np.array([-.035,0,.045]),.050)]
            hp=B['Hips'][1];new=[];yh=np.arctan2(fh[0],-fh[1]);yb=np.arctan2(fw[0],-fw[1]);dy=(yh-yb+np.pi)%(2*np.pi)-np.pi;RYm=[rot(Z,np.degrees(yb+dy*(1-m_))) for m_ in(.45,.70,.85,.95,1.)];fwp=W0['Hips'][0]@np.array([0,-1.,0]);fw1=W1['Hips'][0]@np.array([0,-1.,0]);om=((np.arctan2(fw1[0],-fw1[1])-np.arctan2(fwp[0],-fwp[1])+np.pi)%(2*np.pi)-np.pi)/(s.h*s.sub)*spin;wd=np.asarray(wind,float)
            for ci,c in enumerate(s.C):
                R,P=B[c['root']];p=P+R@c['off'];T=s.t[ci].copy();v=s.v[ci].copy();dirs=[]
                if c['g'] in HOLD:
                    q_=HOLD[c['g']];tip=p+R@sum(c['rest']);old=c.get('tip',tip);c['tip']=tip;V=(tip-old)/s.h;x,dx=c.get('flt',(np.zeros(3),np.zeros(3)))
                    dx=dx+(q_['w']**2*(V-x)-2*q_['z']*q_['w']*dx)*s.h;x=x+dx*s.h;c['flt']=(x,dx)
                    for i in range(c['k']):
                        way=nrm(R@c['rest'][i]);lag=-(x-way*(x@way));l=np.linalg.norm(lag);an=q_['lim']*q_['part'][i]*np.tanh(q_['gain']*l/q_['lim']);to=rot(np.cross(way,lag),an)@way if l>1e-7 else way
                        T[i]=p+to*c['len'][i];R=fromto(way,to)@R;dirs.append((R,p));p=T[i]
                    new.append((T,v*0,dirs));continue
                kin=dict(skirt=RY,back=RYh if True else RY,sleeve=None,aho=None,fringe=RYh)[c['g']]
                for i in range(c['k']):
                    if c['g']=='sleeve':
                        d0=R@c['rest'][i];g=c['q']['g'][i];d=nrm(d0*(1-g)+np.array([0,0,-1.])*g*np.linalg.norm(d0)*(1.6 if c['n'].endswith('Down') or True else 1))
                    elif c['g']=='aho': d=nrm(R@c['rest'][i])
                    else: d=s.goal(c,i,R,RYm[i] if c['g']=='back' else kin,None)
                    goal=p+d*c['len'][i]
                    if c['g']=='skirt':       # neighbours pull each other: the cloth is one ring
                        k=s.sk.index(ci);L,Rr=s.C[s.sk[k-1]],None;a,b=s.sk[k-1],s.sk[(k+1)%len(s.sk)];dl=(s.t[a][i]-s.g0[a][i])+(s.t[b][i]-s.g0[b][i]) if hasattr(s,'g0') else 0;goal=goal+dl*.24
                    if c['g']=='back' and hasattr(s,'g0'):
                        k=s.bk.index(ci);nb=[s.bk[q] for q in(k-1,k+1) if 0<=q<len(s.bk)];goal=goal+sum(s.t[a][i]-s.g0[a][i] for a in nb)*(.34/len(nb))
                    acc=(goal-T[i])*c['q']['k'][i]-(v[i]-(.62*om)*np.array([-(T[i][1]-hp[1]),T[i][0]-hp[0],0])*(c['g'] in('skirt','back','sleeve')))*c['q']['c'][i]
                    if c['g'] in('skirt','back','sleeve'): acc=acc+wd*(.25+.25*i)*dict(back=1,skirt=.35,sleeve=.4)[c['g']]+om*om*np.array([T[i][0]-hp[0],T[i][1]-hp[1],0])*(.55 if c['g']=='skirt' else .45)
                    v[i]+=acc*s.h;q=(T[i]+v[i]*s.h)[None].copy()
                    if c['g']=='skirt':
                        for a,b,r in cap_leg: q=capsule(q,a,b,r)
                    if c['g']=='back':
                        for a,b,r in trunk+cap_arm: q=capsule(q,a,b,r)
                        l=RY.T@(q[0]-hp);z=l[2]+J['Hips'][2]
                        if .10<z<.66 and l[1]+J['Hips'][1]>-.04:
                            cy=np.interp(z,s.zs,s.cy);rx=np.interp(z,s.zs,s.rx)+.012;ry=np.interp(z,s.zs,s.ry)+.014;e=np.array([l[0]/rx,(l[1]+J['Hips'][1]-cy)/ry]);m=np.linalg.norm(e)
                            if m<1: e/=max(m,1e-6);l=np.array([e[0]*rx,e[1]*ry+cy-J['Hips'][1],l[2]]);q[0]=hp+RY@l
                    if c['g']=='sleeve':
                        a=c['n'].split('_')[1];sd='Left' if a=='L' else 'Right';q=capsule(q,B[sd+'ForeArm'][1],B[sd+'Hand'][1]+(B[sd+'Hand'][1]-B[sd+'ForeArm'][1])*.35,.020);q=capsule(q,*trunk[0])
                    to=nrm(q[0]-p);way=nrm(R@c['rest'][i]);
                    lim=dict(skirt=[16,20,24,28],back=[58,40,34,32,32],sleeve=[62,62],aho=[40]*3,fringe=[28]*2)[c['g']][i];an=np.degrees(np.arccos(np.clip(way@to,-1,1)))
                    if an>lim: to=fromto(way,to);ax=np.cross(way,q[0]-p);to=rot(ax,lim)@way
                    nt=p+to*c['len'][i];v[i]=np.clip((nt-T[i])/s.h,-6,6) if np.linalg.norm(q[0]-(T[i]+v[i]*s.h))>1e-7 else v[i]-to*(v[i]@to)*.9
                    T[i]=nt;R=fromto(way,to)@R;dirs.append((R,p));p=nt
                new.append((T,v,dirs))
            # the cloth between the chains has to stay outside the legs: the ring is widened where a leg comes too close
            Lp=[]
            for a in('Left','Right'):
                hpj,kn,an=B[a+'UpLeg'][1],B[a+'Leg'][1],B[a+'Foot'][1]
                for u in(.35,.6,.8,1.): Lp.append((hpj*(1-u)+kn*u,.050*(1-u)+.042*u))
                for u in(.2,.4,.6,.8,1.): Lp.append((kn*(1-u)+an*u,.042*(1-u)+.032*u))
                Lp.append((an+B[a+'Foot'][0]@np.array([0,-.055,-.015]),.030))
            K8=len(s.sk);RT=np.stack([new[c][0] for c in s.sk]);RP=np.stack([s.C[c]['root'] and B['Hips'][1]+B['Hips'][0]@s.C[c]['off'] for c in s.sk]);RT0=RT.copy()
            for _ in range(3):
                for i in range(RT.shape[1]):
                    lo=RT[:,i];hi=RP if i==0 else RT[:,i-1]
                    for q,rad in Lp:
                        zt,zb=hi[:,2].mean(),lo[:,2].mean()
                        if q[2]<zb-.035 or q[2]>zt: continue
                        w=np.clip((zt-q[2])/max(zt-zb,1e-6),0,1);ring=hi*(1-w)+lo*w;cn=ring.mean(0)
                        for k in range(K8):
                            a,b=ring[k,:2],ring[(k+1)%K8,:2];e=b-a;nn=np.array([e[1],-e[0]]);nn/=max(np.linalg.norm(nn),1e-9);nn=nn if nn@((a+b)/2-cn[:2])>0 else -nn
                            t=np.clip((q[:2]-a)@e/max(e@e,1e-9),0,1);dd=(q[:2]-(a+t*e))@nn+rad+.010
                            if dd>0 and 0<(q[:2]-a)@e<e@e:
                                g=w/max(w*w*((1-t)**2+t*t),.25);RT[k,i,:2]+=nn*dd*(1-t)*g*.8;RT[(k+1)%K8,i,:2]+=nn*dd*t*g*.8
            for k,ci in enumerate(s.sk):
                if np.abs(RT[k]-RT0[k]).max()<1e-6: continue
                c=s.C[ci];T,v,_d=new[ci];R,P=B[c['root']];p=P+R@c['off'];dirs=[]
                for i in range(c['k']):
                    to=nrm(RT[k,i]-p);way=nrm(R@c['rest'][i]);nt=p+to*c['len'][i];push=nt-T[i];v[i]=v[i]+np.clip(push/s.h,-2.5,2.5)*.35;T[i]=nt;R=fromto(way,to)@R;dirs.append((R,p));p=nt
                new[ci]=(T,v,dirs)
            # where every chain would be without neighbours (for the ring coupling)
            g0=[]
            for ci,c in enumerate(s.C):
                if c['g'] not in('skirt','back'): g0.append(None);continue
                R,P=B[c['root']];p=P+R@c['off'];Q=[]
                for i in range(c['k']): d=s.goal(c,i,R,RY if c['g']=='skirt' else RYm[i],None);R=fromto(R@c['rest'][i],d)@R;p=p+d*c['len'][i];Q.append(p)
                g0.append(np.array(Q))
            s.g0=g0
            for ci,(T,v,dirs) in enumerate(new): s.t[ci]=T;s.v[ci]=v;[out.__setitem__(j,d) for j,d in zip(s.C[ci]['js'],dirs)]
        return out
