import numpy as np
from scipy.spatial import cKDTree
from scipy.interpolate import PchipInterpolator as PC
_zm=PC([.80,.845,.8520,.8643,.8715,.8775,.8900,.9000,1.05],[.80,.845,.8530,.8670,.8768,.8826,.8932,.9000,1.05])     # features go up, chin and eyes stay
_xs=PC([.80,.845,.851,.856,.862,.870,.877,.885,.896,1.05],[1,1,.94,.90,.835,.875,.922,.964,1,1])                       # narrower jaw, from the overlay
def _st(a,b,x): t=np.clip((x-a)/(b-a),0,1);return t*t*(3-2*t)
def warp(P):
    P=np.array(P,float);w=_st(-.030,-.046,P[:,1])*_st(.034,.020,np.abs(P[:,0]));k=_xs(P[:,2]);wy=_st(-.002,-.022,P[:,1])
    P[:,0]*=1+(k-1)*wy;P[:,2]+=(_zm(P[:,2])-P[:,2])*w;return P
EAR_UP=.0066
def ear_up(V,F,I):
    from collections import Counter
    e=Counter()
    K={}
    for f in F:
        for a in f: K[a]=tuple(np.round(V[a],5))
        for a,b in zip(f,f[1:]+f[:1]): e[tuple(sorted((tuple(np.round(V[a],5)),tuple(np.round(V[b],5)))))]+=1
    bd=np.array([p for k,c in e.items() if c==1 for p in k]);bd=bd[(bd[:,1]>-.013)&(np.abs(bd[:,0])>.03)]
    ear=sorted({v for f,i in zip(F,I) if i in(103,105) for v in f});V=V.copy()
    for sg in(1,-1):
        e=np.array([v for v in ear if V[v,0]*sg>0]);c=V[e].mean(0);d=cKDTree(V[e]).query(V)[0];w=np.where(V[:,0]*sg>.018,_st(.016,0,d),0)
        pin=_st(0,.0085,cKDTree(bd).query(V)[0]);w=w*pin;S_=1-.06*(d<1e-9)*pin;V=c+(V-c)*S_[:,None];V[:,2]+=EAR_UP*w
    return V
