import numpy as np
from scipy.interpolate import PchipInterpolator as PC
_zm=PC([.80,.8187,.826,.8355,.843,.850,.857,.868,.88,1.05],[.80,.8187,.8272,.8400,.8475,.8533,.8592,.8685,.88,1.05])   # mouth +.0045, nose +.003, chin and eyes stay
_xs=PC([.80,.8180,.8215,.824,.830,.836,.842,.848,.855,.877,1.05],[.93,.74,.86,.90,.945,.965,.977,.992,1.02,1,1])          # jaw, from the overlay
def _st(a,b,x): t=np.clip((x-a)/(b-a),0,1);return t*t*(3-2*t)
def warp(P):
    P=np.array(P,float);w=_st(-.066,-.080,P[:,1])*_st(.036,.020,np.abs(P[:,0]));k=_xs(P[:,2]);wy=_st(-.030,-.058,P[:,1])
    P[:,0]*=1+(k-1)*wy;P[:,2]+=(_zm(P[:,2])-P[:,2])*w;return P
def ear_up(V,F,I): return V
