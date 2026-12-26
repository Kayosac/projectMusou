import pickle,numpy as np
d=pickle.load(open('head2.pkl','rb'));P=[];
for V,F in((d['A'],d['FA']),(d['SV'],d['SF'])):
    for f in F:
        for a,b in zip(f,f[1:]+f[:1]): P.append((V[a],V[b]))
ref={.820:.0050,.823:.0118,.826:.0165,.829:.0212,.832:.0258,.835:.0298,.838:.0324,.841:.0351,.844:.0368,.847:.0388,.850:.0410,.856:.0432}
for z,r in ref.items():
    x=max([ (a+(b-a)*(z-a[2])/(b[2]-a[2]))[0] for a,b in P if (a[2]-z)*(b[2]-z)<=0 and a[2]!=b[2] and min(a[1],b[1])<-.05] or [0]);print(z,'ref',r,'model',round(x,4),'k',round(r/max(x,1e-6),3))
