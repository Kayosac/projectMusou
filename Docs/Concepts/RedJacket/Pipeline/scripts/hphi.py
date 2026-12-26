"""true-width coordinate around the head: phi(angle), metres, measured where the red border runs"""
import numpy as np
D=np.load('hfield.npz');V,T,s,cs,sn,br,vn=[D[k] for k in('V','T','s','cs','sn','br','vn')];n=len(V)
P=V[T];N=np.cross(P[:,1]-P[:,0],P[:,2]-P[:,0]);A2=np.linalg.norm(N,axis=1);Nu=N/np.maximum(A2,1e-13)[:,None]
G=np.stack([np.cross(Nu,P[:,2]-P[:,1]),np.cross(Nu,P[:,0]-P[:,2]),np.cross(Nu,P[:,1]-P[:,0])],1)/np.maximum(A2,1e-9)[:,None,None]
an=np.unwrap(np.arctan2(sn,cs)[T],axis=1);g=np.einsum('ti,tid->td',an,G);ga=np.linalg.norm(g,axis=1);am=(np.degrees(an.mean(1))-0)%360;sm=s[T].mean(1);out=((Nu*(P.mean(1)-np.array([0,.012,.91]))).sum(1)>0)
def phi(lo,hi):
    q=(sm>lo)&(sm<hi)&out;a=am[q];o=np.argsort(a);a=a[o];w=(A2[q]/2)[o]           # area of a thin band / its height = width
    c=np.cumsum(w)/(hi-lo);return a,c
if __name__=='__main__':
    a,c=phi(.150,.190);print('total width',c[-1])
    f=lambda d:float(np.interp(d%360,a,c))
    for k,v in D['tips']: print(k,'ang %.1f'%(np.degrees(np.arctan2(sn[v],cs[v]))%360),'phi %.3f'%f(np.degrees(np.arctan2(sn[v],cs[v]))),'s %.3f'%s[v],end=' | ')
    print();print([(d,round(f(d),3)) for d in range(0,361,15)])
    # lock widths in phi at the saddle
    for k,v in D['tips']:
        m=(br==k)&(vn@np.array([0,1,0])>-2);q=np.degrees(np.arctan2(sn[m],cs[m]))%360;print(k,'phi range %.3f..%.3f'%(f(np.percentile(q,3)),f(np.percentile(q,97))),end=' | ')
