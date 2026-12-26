"""the new face mesh from the front -> out/topology.png. Look for clean rings around the eye and the mouth and no thin triangles"""
import sys;sys.path.insert(0,'__WORK__')
import pickle,numpy as np,matplotlib;matplotlib.use('Agg');import matplotlib.pyplot as plt
from matplotlib.collections import PolyCollection
d=pickle.load(open('head2.pkl','rb'));A,FA=d['A'],d['FA'];fig,ax=plt.subplots(1,3,figsize=(33,15))
for a,b in zip(ax,(None,(.004,.052,.855,.893),(-.001,.024,.8255,.8575))):
    a.add_collection(PolyCollection([A[list(q)][:,[0,2]] for q in FA],facecolor=(1,.82,.72,.6),edgecolor='k',lw=1));a.autoscale();a.set_aspect('equal')
    if b: a.set_xlim(b[0],b[1]);a.set_ylim(b[2],b[3])
plt.tight_layout();plt.savefig('out/topology.png',dpi=55)
