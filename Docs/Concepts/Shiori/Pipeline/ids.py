"""Shiori: which island is what (numbers from seg1.py)"""
import numpy as np
def groups(d='__WORK__/'):
    isl=np.load(d+'isl.npy');cid=np.load(d+'cid.npy');cen=np.load(d+'fcen.npy');col=np.load(d+'fcol.npy');G={}
    for i in range(isl.max()+1):
        m=isl==i;c=np.median(col[m],0);k=np.bincount(cid[m]).argmax();z=cen[m][:,2];G[i]=(k,c,cen[m].mean(0),cen[m].min(0),cen[m].max(0),m.sum())
    return isl,cid,cen,col,G
if __name__=='__main__':
    isl,cid,cen,col,G=groups();h=[]
    for i,(k,c,m,lo,hi,n) in G.items():
        if k==1 and 170<c[0]<215 and 6<c[0]-c[2]<40 and abs(c[0]-c[1])<25: h.append(i);
    print('hair',h);
    print('other comp1');
    for i,(k,c,m,lo,hi,n) in G.items():
        if k==1 and i not in h: print(i,n,c.astype(int),lo.round(3),hi.round(3))
HAIR=[7,8,17,30,33,34,35,36,37,38,39,57,62,65,66,67,68,69,70,71,72,73,74,86,92,96,107,109,110,111,112,127,134,141,142,144,145,146]
AHOGE=[32]
