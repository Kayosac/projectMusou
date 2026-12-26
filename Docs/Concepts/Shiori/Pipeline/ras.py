import ctypes,numpy as np
L=ctypes.CDLL('__WORK__/libras.so')
def tris(F):
    T=[];src=[];cor=[]
    for i,f in enumerate(F):
        for k in range(1,len(f)-1): T.append((f[0],f[k],f[k+1]));src.append(i);cor.append((0,k,k+1))
    return np.array(T),np.array(src),np.array(cor)
def raster(F,UV,W,H=None,ex=.75):
    H=H or W;T,src,cor=tris(F)
    t=np.array([[UV[s][c] for c in cc] for s,cc in zip(src,cor)],np.float32);t[...,0]*=W;t[...,1]=(1-t[...,1])*H
    t=np.ascontiguousarray(t.reshape(-1,6));id=np.full(W*H,-1,np.int32);b=np.zeros((W*H,2),np.float32)
    P=ctypes.c_void_p;L.ras(len(t),t.ctypes.data_as(P),W,H,id.ctypes.data_as(P),b.ctypes.data_as(P),ctypes.c_float(ex))
    return id.reshape(H,W),b.reshape(H,W,2),T,src
def interp(id,b,T,A):
    """per-vertex attribute -> texels (only valid ones), returns mask, values"""
    m=id>=0;t=T[id[m]];u=b[m];A=np.asarray(A,np.float32)
    if A.ndim==1: A=A[:,None]
    return m,A[t[:,0]]*(1-u[:,:1]-u[:,1:])+A[t[:,1]]*u[:,:1]+A[t[:,2]]*u[:,1:]
