"""Two stranded trawlers. Coordinates on each vessel run aft, to the camera side and up."""
import bpy, bmesh
from math import cos,sin,pi,sqrt,tau
from mathutils import Vector as V
from random import Random
from common import ground, at_y, project, group, material

A=.629
B=sqrt(1-A*A)
O=V((.27,39.2,0))
X,Y,Z=V((1,0,0)),V((0,1,0)),V((0,0,1))
def pos(p):
    d,w,h=p
    return O+V((A*d+B*w,B*d-A*w,h))
def local(p):
    a,b,h=V(p)-O
    return V((A*a+B*b,B*a-A*b,h))
def ray(u,v,y):
    return local(at_y(u,v,y))
def lerp(a,b,t):
    return a+(b-a)*t
def profile(x,stations):
    for (a,b),(c,d) in zip(stations,stations[1:]):
        if x<=c:
            return lerp(b,d,max(0,(x-a)/(c-a)))
    return stations[-1][1]
def make_paints():
    paints={}
    for key,col,r,m,bump in [
      ('petrol','2a3034',.39,.42,.005),('panel','313739',.38,.43,.004),
      ('seam','16171a',.54,.52,0),('keel','934638',.47,.28,.007),
      ('patch','a35543',.45,.25,.006),('stripe','e4d3b8',.41,.3,.004),
      ('cabin','efdfc6',.4,.28,.003),('white','faecd5',.32,.44,0),
      ('rust','8b4a27',.6,.22,.008),('deck','59554c',.56,.34,.003),
      ('brass','b99764',.31,.65,.001),('steel','a4a29f',.29,.78,0),
      ('rail','efdfc8',.31,.56,0),('glass','212a32',.121,.63,0),
      ('cable','343135',.61,.38,0),('tyre','211e1b',.79,0,.004),
      ('yellow','ed9f1c',.37,.43,.003),('ochre','b27119',.41,.45,.005),
      ('light','ffe8c2',.21,.13,0),('rope','b2976d',.69,.04,.003),
      ('line','e3c49b',.72,.03,.002),('net','26413b',.71,.08,.003),
      ('twine','416257',.65,.07,.003),('buoy','ec551e',.27,.08,.001),
      ('vent','a9391b',.41,.31,.003),('shell','cab69b',.57,.08,.004)]:
        paints[key]=material('Trawler / '+key,'#'+col,r,m,bump)
    weather_paint(paints)
    return paints

class Part:
    def __init__(self,title):
        self.title=title
        self.v=[]; self.f=[]; self.ids=[]; self.mats=[]; self.smooth=[]
    def face(self,inds,m,s=False):
        if m not in self.mats:
            self.mats.append(m)
        self.f.append(inds); self.ids.append(self.mats.index(m)); self.smooth.append(s)
    def loft(self,rings,m,s=False,closed=True,cap=True):
        n=len(rings[0]); a=len(self.v)
        for ring in rings: self.v.extend(ring)
        for j in range(len(rings)-1):
            q=a+n*j
            for k in range(n if closed else n-1):
                i=q+k; t=q+(k+1)%n
                self.face((i,t,t+n,i+n),m(j,k) if callable(m) else m,s)
        if cap and closed:
            self.face(tuple(range(a+n-1,a-1,-1)),m(0,0) if callable(m) else m)
            self.face(tuple(range(len(self.v)-n,len(self.v))),m(len(rings)-2,0) if callable(m) else m)
    def box(self,c,size,m,r=.0,xf=None,axes=None):
        a,b,h=[i*.5 for i in size]; r=min(r,a*.7,b*.7,h*.7)
        if r<.0001: layers=[(-h,0),(h,0)]
        else: layers=[(-h,r*.80),(-h+r,0),(h-r,0),(h,r*.80)]
        c=V(c)
        rings=[]
        for z,off in layers:
            w=a-off; l=b-off
            if r>0:
                t=r-off
                xy=[(-w+t,-l),(w-t,-l),(w,-l+t),(w,l-t),(w-t,l),(-w+t,l),(-w,l-t),(-w,-l+t)]
            else: xy=[(-w,-l),(w,-l),(w,l),(-w,l)]
            ring=[]
            for x,y in xy:
                p=c+(V((x,y,z)) if not axes else axes[0]*x+axes[1]*y+axes[2]*z)
                ring.append(xf(p) if xf else p)
            rings.append(ring)
        self.loft(rings,m)
    def pipe(self,ps,r,m,n=8,hint=None,s=True):
        ps=list(map(V,ps))
        if len(ps)<2:return
        rings=[]; u=None
        for i,p in enumerate(ps):
            e=(ps[min(i+1,len(ps)-1)]-ps[max(i-1,0)]).normalized()
            if u is None: u=(hint or (Z if abs(e.z)<.94 else X))
            v=e.cross(u).normalized();u=v.cross(e)
            radius=(r[i] if isinstance(r,(tuple,list)) else r)
            rings.append([p+radius*(cos(t*tau/n)*u+sin(t*tau/n)*v) for t in range(n)])
        self.loft(rings,m,s)
    def tube(self,a,b,r,m,n=8):
        self.pipe((a,b),r,m,n)
    def sphere(self,c,r,m,n=12,scale=(1,1,1)):
        c=V(c); rings=[]
        for j in range(n//2+1):
            a=pi*(j/(n//2)-.5)*.995
            rings.append([c+r*V((cos(i*tau/n)*cos(a)*scale[0],sin(i*tau/n)*cos(a)*scale[1],sin(a)*scale[2])) for i in range(n)])
        self.loft(rings,m,True)
    def beam(self,a,b,w,h,m,fillet=.016,up=Y):
        e=(V(b)-V(a)).normalized()
        k=e.cross(up).normalized()
        self.box((V(a)+V(b))*.5,((V(b)-V(a)).length,w,h),m,fillet,axes=(e,k.cross(e),k))
    def finish(self,near_only=False,far_only=False):
        for j in range(1 if far_only else 0,1 if near_only else 2):
            if j==0:
                vs=[pos(p)-O for p in self.v]
            else:
                if far_only:
                    vs=[v-roots[j].location for v in self.v]
                elif self.title.startswith('06 '):
                    vs=[distant((d-1.48*max(0,h-5)/5,w,h-.22*max(0,h-5))) for d,w,h in self.v]
                else:
                    vs=list(map(distant,self.v))
            mesh=bpy.data.meshes.new(self.title)
            mesh.from_pydata(vs,[],self.f)
            for mat in self.mats:
                mesh.materials.append(paints['ochre' if j and self.title.startswith('01') and mat in ('panel','petrol') else mat])
            mesh.polygons.foreach_set('material_index',self.ids)
            mesh.polygons.foreach_set('use_smooth',self.smooth)
            bm=bmesh.new();bm.from_mesh(mesh)
            bmesh.ops.recalc_face_normals(bm,faces=bm.faces)
            bm.to_mesh(mesh);bm.free()
            obj=bpy.data.objects.new(('F/V 01  /  ' if not j else 'F/V 02  /  ')+self.title,mesh)
            cols[j].objects.link(obj);obj.parent=roots[j]

def distant(p):
    d,w,h=p
    h2=.356*h if h<4.7 else 1.673+(h-4.7)*.913
    shift=max(0,min(1,(h-4.7)/1.22))*max(0,min(1,(24-d)/5))
    return V((-.253*d-.22*w+.192*max(0,h-5)-.147*w*shift+.158*shift,
              .117*d-.495*w,h2+.006*d-.082*w*shift
              -.185*max(0,1-h/3.44)+.166*min(1,h/4)*max(0,(d-13)/25)))

def width(d):
    return profile(d,[(0,.035),(.4,.87),(1,1.58),(1.8,2.25),(2.8,2.86),(4,3.43),(5.5,3.86),(7,4.08),(9,4.2),(28,4.2),(34,4.12),(37.45,3.92),(38,3.66),(38.3,3.2)])
def sheer(d):
    return profile(d,[(0,4.58),(.5,4.74),(1.8,5.02),(4,5.16),(7,5.14),(10,4.98),(14,4.96),(19,4.75),(25,4.54),(32,4.5),(38.3,4.58)])
def keel(d):
    return profile(d,[(0,.42),(.3,.089),(1,0),(14,0),(20,.16),(26,.5),(32,.88),(36,1.47),(38.3,2.23)])
def side(d,i,k=1,off=0):
    # The stem sweeps outwards over the bulb. Aft stations lift into a counter stern.
    x=profile(i,[(0,4.05),(1,3.68),(2,3.35),(3,3.15),(4,3.2),(5,3.54),(6,3.43),(7,3.22),(8,2.98),(9,2.0),(10,1.01),(11,.16),(12,0)])
    w=profile(i,[(0,.08),(1,.34),(2,.58),(3,.76),(4,.875),(5,.935),(6,.959),(7,.974),(8,.987),(9,.996),(10,1.004),(11,1.002),(12,1.)])
    if i<7 and d<2.4: w*=.75+.25*d/2.4
    h=profile(i,[(0,0),(1,.022),(2,.067),(3,.132),(4,.21),(5,.282),(6,.363),(7,.455),(8,.51),(9,.627),(10,.789),(11,.966),(12,1)])
    # Rolled and cut back on the far side of the stem.
    beam=width(d)*w
    height=lerp(keel(d),sheer(d),h)
    if k<0:
        beam=min(beam,.031+d*(.086+.032*d+.173*h*h))
        height-=h*.56*min(1,d/3)*max(0,min(1,(12-d)/4))
    q=V((d+x*max(0,1-d/7.6)**2,k*(beam+off),height))
    return q+V((-B,A,0))*(1-h)**2*max(0,1-d/34)*1.34
stations=[0,.25,.5,.75,1,1.4,1.8,2.3,2.8,3.4,4,4.75,5.5,6.25,7,8,9,10,11,12,13,14,15,16,17,18,19,20,21,22,23,24,25,26,27,28,29,30,31,32,33,34,35,36,37,37.45,38,38.3]
def hull():
    a=Part('01   Riveted hull • bulb & keel')
    def mat(j,k):
        r=min(k,24-k)
        if k==12:return 'deck'
        if r<6:return 'patch' if rng.random()<.08 else 'keel'
        return 'panel' if rng.random()<.18 else 'petrol'
    # Ring order from the keel over the weather deck, then down to the keel.
    rings=[[side(d,i,1) for i in range(13)]+[side(d,i,-1) for i in range(12,-1,-1)] for d in stations]
    a.loft(rings,mat,True)
    # Close both ends with separate transverse plate courses.
    del a.f[-2:],a.ids[-2:],a.smooth[-2:]
    for offset in [0,(len(stations)-1)*26]:
        for i in range(12):
            a.face(tuple(offset+j for j in [i,i+1,24-i,25-i]),'petrol' if i>=6 else 'keel')
    for i in [5,6,8,10,11]:
        a.tube(side(38.3,i,-1)+X*.01,side(38.3,i,1)+X*.01,.021,'seam')
    for w in [-2.278,0,2.278]:
        p=V((38.33,w,4.042))
        a.box(p,(.117,.68,.277),'panel',.048)
        a.box(p+X*.081,(.099,.538,.174),'seam',.038)
        for k in [1,-1]:
            q=p+Y*(k*.319)
            a.tube(q,q+X*.091,.038,'brass',6)
    a.tube((38.345,-3.125,3.747),(38.345,3.125,3.747),.061,'steel')
    a.pipe([V((d,0,keel(d)+.114)) for d in stations if d>4],.119,'seam',10)
    for k in [1,-1]:
        a.pipe([side(d,12,k,.016) for d in stations],.071,'steel',10)
        a.pipe([side(d,11,k,.012) for d in stations],.023,'seam',6)
        for i in [5,6,7,10]:
            a.pipe([side(d,i,k,.006) for d in stations],.012,'seam',5)
        for d in [1.4,3.4,5.5,8,11,14,17,20,23,26,29,32,35,37.45]:
            a.pipe([side(d,i,k,.005) for i in range(2,12)],.009,'seam',5)
            for i in [7.2,9.8,11.2]:
                a.sphere(side(d,i,k,.019),.028,'rust',6)
        a.pipe([side(d,9,k,.038) for d in stations if d>=7],.062,'steel',9)
        a.pipe([side(d,9,k,.025)-Z*.08 for d in stations if d>=7],.046,'seam',6)
    a.tube(side(38.3,12,-1),side(38.3,12,1),.072,'steel')
    a.finish()
    a=Part('02   Ivory chevrons & fouling')
    for k in [-1,1]:
        for lo,hi,end,thick in [(2.6,3.12,5.81,2.22),(4.65,5.14,8.138,.83),(8.61,9.35,10.83,1.3)]:
            bands=[]
            for n in range(31):
                t=n/30
                i=6+t*(5.46 if lo<4 else 3.19 if lo<8 else 4.806)
                d=lerp(lo,end,t)+(.524*t*(1-t) if lo>4 else .081*sin(pi*t))
                w=lerp(hi-lo,thick,t)
                def surface(t):
                    below=max(x for x in stations if x<=t)
                    above=min(x for x in stations if x>t)
                    def row(z):
                        j=int(i)
                        return side(z,j,k,.028).lerp(side(z,j+1,k,.028),i-j)
                    return row(below).lerp(row(above),(t-below)/(above-below))
                bands.append([surface(d+w*b/5) for b in range(6)])
            a.loft(bands,'stripe',False,False,False)
        for _ in range(245 if k>0 else 40):
            d=rng.choice([4.5,7.5,10,15,19,23,26])+rng.gauss(0,.52)
            i=rng.uniform(1.95,3.58)+rng.uniform(0,1.4)**2
            q=side(d,i,k,.02)
            a.tube(q,q+Y*(.046*k)+Z*.02,[rng.uniform(.023,.061),.014],rng.choice(['shell','shell','rope','seam']),5)
    a.finish(True)

def upper(p):
    d,w,h=p
    return V((13.64+.93*(d-13.4)-.23*(h-7.1),w,h-.236+.177*w-.094*(d-13.4)))
def lower(p):
    d,w,h=p
    return V((11.71+.838*(d-10.12),w*.902,h+.112*w-.047*(d-13.4)))
def wheelhouse():
    a=Part('03   Forecastle • access gallery')
    def box(c,dim,m,r=.016):a.box(c,dim,m,r,lower)
    def pipe(p,q,r,m):a.tube(lower(p),lower(q),r,m)
    box((15.28,0,5.045),(10.45,7.54,1.01),'cabin',.06)
    box((15.28,0,5.532),(10.85,7.85,.157),'white',.045)
    box((15.28,0,5.444),(10.84,7.87,.066),'rust')
    box((15.12,0,5.91),(4.82,4.35,.694),'cabin',.034)
    box((15.12,0,6.192),(4.89,4.46,.102),'seam')
    box((18.245,0,5.774),(1.452,4.11,.39),'cabin',.034)
    for k in [-1,1]:
        for i in range(8):
            d=10.76+i*1.281
            box((d,3.784*k,5.23),(.032,.033,.397),'steel')
            if i%3==0:
                box((d+.45,3.79*k,5.17),(.38,.047,.393),'petrol',.03)
                box((d+.45,3.825*k,5.17),(.285,.04,.291),'glass',.027)
            if i%3==1:
                pipe((d+.42,k*3.79,5.22),(d+.42,k*3.855,5.22),.178,'brass')
                pipe((d+.42,k*3.855,5.22),(d+.42,k*3.873,5.22),.128,'glass')
        for d in [10.18,11.8,13.32,15.13,16.92,18.81,20.47]:
            pipe((d,k*3.83,5.6),(d,k*3.83,6.16),.022,'rail')
        for h in [5.88,6.16]:
            pipe((10.18,k*3.83,h),(20.47,k*3.83,h),.02,'rail')
        for d in [13.41,14.69,16.14]:
            box((d,k*2.187,5.909),(.893,.038,.529),'panel',.047)
            box((d,k*2.216,5.909),(.785,.039,.436),'glass',.047)
        for d in [11.1,11.44,11.78,12.12,12.46,12.8]:
            pipe((d,2.5*k,5.59),(d,2.55*k,5.68),.029,'rust')
        for d in [10.18,20.47]:
            for w in [0.8,2.23]:
                pipe((d,k*w,5.6),(d,k*w,6.16),.022,'rail')
        for h in [5.88,6.16]:
            for d in [10.18,20.47]:
                pipe((d,0,h),(d,k*3.83,h),.021,'rail')
    for w in [-2.61,-1.28,0,1.28,2.61]:
        box((10.018,w,5.276),(.092,.409,.242),'panel',.018)
        box((9.967,w,5.276),(.04,.345,.168),'glass')
        box((12.686,w*.662,5.98),(.1,.755,.371),'panel')
        box((12.623,w*.662,5.98),(.057,.68,.299),'glass')
    for w in [-3.53,-3.07]:
        pipe((9.887,w,4.993),(9.887,w,6.167),.026,'rail')
    for i in range(6):
        pipe((9.887,-3.53,5.071+i*.199),(9.887,-3.07,5.071+i*.199),.02,'steel')
    for w in [-3.11,-2.69]:
        pipe((20.63,w,4.651),(20.63,w,6.183),.028,'rail')
    for i in range(8):
        pipe((20.63,-3.11,4.773+i*.199),(20.63,-2.69,4.773+i*.199),.022,'steel')
    for w in [-1.68,1.68]:
        box((20.542,w,5.03),(.071,.746,.739),'panel',.019)
        for i in range(7):
            box((20.596,w,4.788+i*.082),(.056,.619,.038),'steel',.008)
    a.finish()
    a=Part('04   Bridge • window mullions')
    def box(c,dim,m,r=.017):a.box(c,dim,m,r,upper)
    def pipe(p,q,r,m):a.tube(upper(p),upper(q),r,m)
    box((15.88,0,6.978),(5.391,4.61,1.387),'cabin',.045)
    box((15.88,0,6.209),(5.544,4.791,.18),'panel',.038)
    box((15.88,0,6.453),(5.552,4.755,.354),'cabin',.028)
    box((15.88,0,6.657),(5.581,4.788,.053),'rust',.012)
    box((15.88,0,7.61),(5.806,5.02,.14),'seam',.04)
    for d,k in [(13.185,-1),(18.575,1)]:
        for j in range(6):
            w=(j-2.5)*.743
            box((d+.036*k,w,7.092),(.094,.744,.899),'panel',.025)
            box((d+.091*k,w,7.092),(.051,.682,.814),'glass',.02)
            if j!=0:
                box((d+.126*k,w-.366,7.092),(.06,.048,.927),'seam',.013)
                box((d+.147*k,w-.37,7.092),(.04,.015,.905),'steel',.006)
            if k<0 and j in [1,3,5]:
                pipe((d-.158,w-.23,6.71),(d-.166,w+.057,7.21),.012,'tyre')
                pipe((d-.168,w-.23,6.91),(d-.168,w+.187,7.341),.013,'tyre')
            if k<0:
                box((d-.091,w,6.424),(.026,.026,.291),'rust',.005)
    for k in [-1,1]:
        for d in [13.76,14.85,16.355,17.89]:
            box((d,2.334*k,7.088),(.926,.094,.707),'panel',.043)
            box((d,2.388*k,7.088),(.819,.061,.602),'glass',.021)
        box((16.326,2.321*k,6.782),(1.204,.039,1.312),'rust')
        box((16.326,2.35*k,6.782),(1.123,.044,1.22),'cabin')
        box((16.326,2.413*k,7.057),(.755,.039,.615),'glass',.009)
        pipe((15.93,k*2.418,6.617),(16.13,k*2.419,6.617),.026,'brass')
        pipe((18.45,k*2.392,6.01),(18.45,k*2.392,7.61),.046,'rust')
        box((17.816,2.347*k,6.541),(.99,.053,.408),'vent')
        for d in [15.5,17.51]:
            pipe((d,k*2.394,6.337),(d,k*2.394,7.41),.015,'white')
    # Inset coaming around the roof.
    a.loft([[upper((15.85+d*w,t*l,h)) for d,t in [(-1,-1),(1,-1),(1,1),(-1,1)]] for w,l,h in [(3.065,2.607,7.66),(3.065,2.607,7.735),(2.779,2.426,7.958)]],'white')
    for k in [-1,1]:
        for d in [13.211,14.6,15.96,17.26,18.51]:
            pipe((d,k*2.315,7.94),(d,k*2.315,8.499),.0175,'rail')
        for h in [8.224,8.499]:
            pipe((13.211,k*2.315,h),(18.51,k*2.315,h),.021,'rail')
        for w in [.4,1.69]:
            box((12.824,k*w,7.801),(.09,.495,.146),'panel')
            box((12.763,k*w,7.806),(.039,.385,.103),'steel')
    for d in [13.211,18.51]:
        for w in [-1.548,-.774,0,.774,1.548]:
            pipe((d,w,7.94),(d,w,8.499),.018,'rail')
        for h in [8.224,8.499]:
            pipe((d,-2.315,h),(d,2.315,h),.02,'rail')
    a.finish()
def antenna():
    a=Part('05   Radio mast • radar & aerials')
    foot=ray(1221,293,51.86)
    tip=ray(1256,126,52.86)
    a.tube(foot-Z*.307,tip,[.196,.039],'white',14)
    for u,v,x,y in [(1190,225,1257,221),(1218,200,1280,194),(1232,149,1274,145)]:
        depth=lerp(51.86,52.86,(293-v)/167)
        p,q=ray(u,v,depth+.46),ray(x,y,depth-.5)
        a.tube(p,q,.045,'rail')
        m=foot.lerp(tip,(293-v)/167)
        for j in [.052,.274,.89]:
            base=p.lerp(q,j)
            a.tube(base,base+Z*.172,.024,'steel')
            a.sphere(base+Z*.207,.061,'light',8)
        a.tube(m-Z*.481,p.lerp(q,.28),.024,'white')
        a.tube(m-Z*.29,p.lerp(q,.79),.024,'white')
    a.sphere(tip,.067,'light')
    for u,v,y in [(1117,240,50.9),(1148,232,50.58),(1286,110,53.3),(1270,148,53.2),(1193,253,52.5)]:
        p=ray(u,v,y);b=V((p.x-.34,p.y,7.62))
        a.tube(b,p,[.02,.01],'rail',6)
        a.tube(b,b+Z*.56,.048,'steel',8)
    for u,v,y,r in [(1303,253,52.9,.46),(1195,269,53.1,.29)]:
        p=ray(u,v,y)
        a.tube(V((p.x,p.y,7.4)),p,.102,'white')
        a.sphere(p,r,'white',20)
        a.tube(p-Z*(r*.786),p-Z*(r*.55),r*.97,'stripe',20)
        a.tube(p-Z*(r*.6),p-Z*(r*.51),r,'steel',20)
        for i in range(8):
            a.sphere(p-Z*(r*.674)+r*.967*(X*cos(i*pi/4)+Y*sin(i*pi/4)),.035,'panel',6)
    p=ray(1196,250,53.1)
    a.box(p,(.25,1.729,.178),'white',.046)
    a.tube(p,p-Z*.369,.084,'rail')
    for w in [1.5,-1.51]:
        a.pipe([upper((16.4,w,7.88)),upper((16.4,w,8.363)),upper((16.64,w,8.497)),upper((16.82,w,8.43))],.118,'vent',10)
    for p in [upper((13.7,-2.1,8.5)),upper((18.38,2.1,8.5))]:
        a.pipe([tip-Z*.744,tip.lerp(p,.48)-Z*.65,p],.011,'seam',5)
    a.finish()


def build():
    global roots,cols,paints,rng
    rng=Random(4521)
    paints=make_paints()
    roots=[];cols=[]
    for title,origin in [('Trawler • 01  /  Black fin',O),('Trawler • 02  /  Yellow fin',(-21.82,97.5,0))]:
        c=group(title)
        obj=bpy.data.objects.new(title,None)
        obj.location=origin;obj.empty_display_type='CIRCLE';obj.empty_display_size=.35
        c.objects.link(obj);cols.append(c);roots.append(obj)
    hull()
    wheelhouse()
    antenna()
    cranes()
    winches()
    rails()
    bow()
    fenders()
    netting()
    distant_tackle()


def sagged(a,p,q,r,amount,m,segments=14):
    a.pipe([V(p).lerp(V(q),i/segments)-Z*(4*i*(segments-i)/segments**2*amount) for i in range(segments+1)],r,m,6)
def pivot(a,p,direction,radius,length):
    d=direction.normalized();r=radius
    a.tube(p-d*length,p+d*length,r,'panel',16)
    for k in [1,-1]:
        t=d*k
        a.tube(p+t*length*.78,p+t*length*1.03,r*1.031,'yellow',16)
        a.tube(p+t*length*1.03,p+t*length*1.16,r*.46,'seam',12)
        a.tube(p+t*length*1.16,p+t*length*1.25,r*.32,'steel',8)
def hydraulic(a,p,q,r):
    d=(q-p).normalized()
    a.tube(p,p.lerp(q,.691),r,'ochre',12)
    a.tube(p.lerp(q,.69),q,r*.62,'steel',12)
    for t in [.044,.627,.688]:
        b=p.lerp(q,t)
        a.tube(b,b+d*.061,r*1.136,'panel',10)
    for b in [p,q]:
        pivot(a,b,Y,r*1.219,r*1.027)
def cranes():
    a=Part('06   Telescopic crane • jack & sheaves')
    b=V((21.166,1.034,4.689))
    p=ray(1334,363,55);q=ray(1365,286,55);t=ray(1404,216,55)
    a.box(b+Z*.28,(1.64,1.667,.77),'panel',.094)
    a.tube(b+Z*.567,b+Z*.671,.805,'brass',16)
    a.tube(b+Z*.67,b+Z*.956,.72,'ochre',16)
    a.beam(b+Z*.77,p,.844,.729,'yellow',.042)
    a.beam(p,q,.533,.645,'yellow',.065)
    a.beam(q,t,.427,.493,'yellow',.047)
    for i,(start,end,w) in enumerate([(p,q,.34),(q,t,.273)]):
        for v in [-1,1]:
            e=v*Y*w
            a.beam(start+e,end+e,.078,.54 if not i else .416,'yellow',.026)
            a.beam(start+e+Y*.04*v,end+e+Y*.04*v,.018,.281,'ochre',.004)
            for t1 in [.117,.514,.898]:
                node=start.lerp(end,t1)
                a.tube(node-e*1.32,node+e*1.32,.056,'yellow')
                a.tube(node-e*1.37,node+e*1.37,.031,'panel')
        d=(end-start).normalized()
        for t1 in [.183,.797]:
            node=start.lerp(end,t1)
            a.beam(node,node+d*.11,2*w+.179,.681 if not i else .54,'yellow',.026)
    pivot(a,p,Y,.334,.43)
    pivot(a,q,Y,.254,.384)
    pivot(a,t,Y,.334,.429)
    hydraulic(a,p-X*.46-Z*.423,q+Z*.34-X*.42,.093)
    hydraulic(a,p+X*.681-Z*.39,q+X*.32+Z*.025,.099)
    for k in [-1,1]:
        e=Y*.327*k
        a.pipe([p+e,q+e-X*.386,t+e-X*.169,t+e+Z*.213],.033,'seam',7)
        sagged(a,p+e+Z*.19,t+e-X*.271,.017,.087,'steel')
        sagged(a,t+e,b-X*1.18+Z*.25+e,.019,.158,'cable')
    a.finish()
    a=Part('07   Stern gantry • hauling rig')
    points=[ray(*p) for p in [(1395,403,57),(1406,339,57),(1432,285,58),(1540,270,63),(1569,326,63.85),(1575,384,64.2)]]
    for i in [0,5]:
        p=points[i];p.z=sheer(p.x)
        a.box(p+Z*.123,(1.229,1.173,.373),'panel',.054)
        a.tube(p+Z*.21,p+Z*.588,.438,'yellow',14)
    for i,(p,q) in enumerate(zip(points,points[1:])):
        axis=(q-p).normalized()
        width=.35 if i not in [0,4] else .53
        a.beam(p,q,width,.353,'yellow',.034)
        for k in [1,-1]:
            e=k*Y*(width*.5+.012)
            a.beam(p+e,q+e,.031,.247,'ochre',.013)
            a.beam(p+e+Y*k*.023,q+e+Y*k*.023,.036,.157,'yellow',.008)
        for t1 in [.152,.85]:
            c=p.lerp(q,t1)
            a.beam(c-axis*.056,c+axis*.056,width+.094,.406,'yellow',.021)
            a.tube(c-Y*width*.72,c+Y*width*.72,.066,'panel',8)
    for i in [1,2,3,4]:
        axis=Y if i not in [2,3] else Y+X*.125
        pivot(a,points[i],axis,.212,.294)
    hydraulic(a,points[0]+X*.513+Z*.211,points[2]-.42*X,.074)
    hydraulic(a,points[5]-X*.411+Z*.29,points[3]+X*.16,.089)
    p=points[2];q=points[3]
    for n in [.196,.746]:
        t=p.lerp(q,n)
        a.box(t+Z*.015,(.255,.497,.411),'panel',.028)
        a.tube(t,t-Z*.377,.062,'steel')
        pivot(a,t-Z*.373,Y,.148,.143)
        for sign in [1,-1]:
            sagged(a,t-Z*.311,V((28.7+sign*1.9,2.365+sign*.516,6.27)),.014,.1,'cable')
    j=p.lerp(q,.509)+Z*.63
    a.tube(p,j,.027,'seam')
    a.tube(q,j,.027,'seam')
    a.tube(j-Z*.673,j,.045,'ochre')
    a.sphere(j,.093,'steel')
    for k in [1,4]:
        sagged(a,points[k],points[5-k],.016,.516,'steel')
    a.finish()
def drum(a,p,axis,r,l):
    d=axis.normalized();u=d.cross(Z).normalized()
    # Spindle, lagging, layered trawl wire, paired cheek plates and hub caps.
    def spindle(t1,t2,w,m,n=20):
        a.tube(p+d*t1,p+d*t2,w,m,n)
    spindle(-l-5*r/6,l+5*r/6,r*.195,'steel')
    spindle(-l,l,r*.811,'net',32)
    lines=int(l/r*17)
    for i in range(lines):
        f=lerp(-l,l,i/lines)
        row=[]
        for j in range(21):
            angle=tau*j/20
            t=f+j/20*l*2/lines
            row.append(p+d*t+(u*cos(angle)+Z*sin(angle))*(r*rng.uniform(.818,.831)))
        a.pipe(row,r*.061,rng.choice(['net','twine','net','seam','net','net']),5)
    for k in [-1,1]:
        t=l*k
        for t1,t2,w,m in [(0,.147,1.07,'panel'),(.14,.178,1.095,'steel'),(.17,.22,1.012,'seam'),(.18,.32,.41,'steel'),(.32,.56,.359,'ochre'),(.54,.71,.399,'panel'),(.68,.83,.252,'steel')]:
            spindle(t+k*t1*r,t+k*t2*r,w*r,m,24)
        for i in range(8):
            q=p+d*(t+k*.258*r)+(u*cos(i*pi/4)+Z*sin(i*pi/4))*r*.33
            a.tube(q,q+d*(k*.087*r),.039*r,'brass',6)
        mount=p+d*(t+k*.656*r)
        base=V((mount.x,mount.y,sheer(mount.x)))
        for j in [1,-1]:
            a.beam(mount,base+u*j*r*.652,.177*r,.237*r,'panel',.033*r,d)
        a.box(base,(.62*r,.62*r,.23*r),'seam',.03*r)
def winches():
    a=Part('08   Hydraulic reels • braided cable')
    drum(a,V((28.41,2.271,5.612)),V((1,.39,0)),1.09,1.365)
    drum(a,V((29.17,-2.131,5.491)),V((1,.03,0)),.866,1.375)
    drum(a,V((23.424,-.11,5.379)),Y,.605,.98)
    a.finish()
    a=Part('09   Deck machinery • fairleads & access')
    for c,size in [((24.24,1.784,5.243),(1.27,1.179,1.245)),((35.01,-2.07,4.77),(3.61,2.4,.743)),((24.74,-2.723,4.884),(1.647,1.391,.701)),((32.97,.27,4.686),(1.772,1.424,.325))]:
        a.box(c,size,'panel',.059)
        a.box(V(c)+Z*size[2]*.5,(size[0]+.066,size[1]+.073,.087),'steel',.029)
        a.box(V(c)+Z*size[2]*.5,(size[0]*.88,size[1]*.88,.11),'deck',.018)
    for d in [23.672,24.967]:
        for w in [1.184,2.413]:
            a.tube((d,w,5.833),(d,w,6.608),.023,'rail')
        for h in [6.178,6.608]:
            a.tube((d,1.184,h),(d,2.413,h),.021,'rail')
    for h in [6.178,6.608]:
        a.tube((23.672,2.413,h),(24.967,2.413,h),.021,'rail')
    for d,w in [(2.902,.633),(6.518,.178),(8.38,.927),(34.84,1.969),(37.267,-1.832)]:
        p=V((d,w,sheer(d)-.063))
        a.box(p+Z*.103,(.971,.701,.249),'tyre',.037)
        for i in [-1,1]:
            q=p+X*i*.222
            a.tube(q+Z*.184,q+Z*.693,.116,'rust',10)
            a.tube(q+Z*.345,q+Z*.642,.132,'panel',10)
            a.tube(q+Z*.637,q+Z*.742,.178,'steel',12)
        a.tube(p+Z*.551-X*.38,p+Z*.551+X*.38,.059,'steel')
    for d,w in [(3.03,.657),(3.32,-.073)]:
        p=V((d,w,5.48))
        a.box(p+Z*.161,(.486,.391,.693),'panel',.046)
        a.box(p+Z*.363,(.519,.43,.429),'steel',.05)
        a.tube(p+Y*.134,p+Y*.357,.168,'rust',10)
        a.tube(p+Y*.353,p+Y*.418,.198,'seam',10)
    p=V((5.593,.691,5.426))
    a.box(p,(.801,.46,.703),'vent',.054)
    a.box(p+Z*.311,(.886,.52,.086),'buoy',.031)
    a.box(p+Y*.22,(.704,.068,.499),'rust',.016)
    for d in [5.318,5.911]:
        a.tube((d,.953,5.206),(d,.953,5.62),.018,'steel')
    a.finish()


def rails():
    a=Part('10   Guardrails • weather deck')
    for k in [1,-1]:
        for d1,d2 in [(0,7.77),(19.24,38.27)]:
            steps=10 if not d1 else 14
            def post(d,f):
                height=lerp(.636,.917,min(1,d/21)) if k>0 else lerp(.411,.731,min(1,d/25))
                return side(d,12,k)-k*.042*Y+Z*(height*f)
            for j in range(steps+1):
                d=lerp(d1,d2,j/steps)
                a.tube(post(d,0),post(d,1),.0225,'rail')
                a.tube(post(d,0),post(d,.21),.035,'rust')
                if j in [0,steps-1]:
                    a.tube(post(d,1),post(d+.42,0),.02,'rail')
            for fraction,r in [(.333,.012),(.666,.013),(1,.024)]:
                a.pipe([post(lerp(d1,d2,j/(steps*3)),fraction) for j in range(steps*3+1)],r,'rail')
        for d in [8,13.05,17.54,29.91,35.1]:
            p=side(d,12,k,-.124)
            a.box(p,(.459,.307,.178),'panel',.031)
            a.tube(p+Z*.15-X*.266,p+Z*.15+X*.266,.073,'steel')
        for d in [9,10.3,11.6]:
            p=side(d,12,k,-.117)
            a.tube(p,p+Z*.581,.022,'rail')
        for h in [.311,.587]:
            a.pipe([side(d,12,k,-.117)+Z*h for d in [9,10.3,11.6]],.019,'rail')
    for w in [-2.3,-1.16,0,1.16,2.3]:
        a.tube((38.27,w,4.58),(38.27,w,5.416),.023,'rail')
    for h in [4.839,5.105,5.416]:
        a.tube((38.27,-3.217,h),(38.27,3.217,h),.019,'rail')
    a.finish()

def catmull(nodes,n):
    nodes=list(map(V,nodes))
    ps=[]
    for i in range(len(nodes)-1):
        a=nodes[max(0,i-1)];b=nodes[i];c=nodes[i+1];d=nodes[min(i+2,len(nodes)-1)]
        for j in range(n):
            f=j/n
            ps.append(.5*((2*b)+(c-a)*f+(2*a-5*b+4*c-d)*f*f+(3*(b-c)+d-a)*f*f*f))
    return ps+[nodes[-1]]
def hawser(a,ps,r,m='rope',fine=False):
    # Three continuous lays, with arc length as the twist parameter.
    length=0;u=None;frames=[]
    for i,p in enumerate(ps):
        e=(ps[min(i+1,len(ps)-1)]-ps[max(0,i-1)]).normalized()
        if u is None: u=(Z if abs(e.z)<.87 else X)
        v=e.cross(u).normalized();u=v.cross(e)
        if i>0:length+=(p-ps[i-1]).length
        frames.append((u,v,length))
    a.pipe(ps,r*.757,m,6)
    for j in range(3):
        line=[]
        for p,(u,v,d) in zip(ps,frames):
            phase=j*tau/3+d*tau/(r*7.7)
            line.append(p+r*.514*(u*cos(phase)+v*sin(phase)))
        a.pipe(line,r*.476,'line' if j==2 else ('rope' if j==1 else m),5 if not fine else 6)
def bow():
    a=Part('11   Hawse pipes • bow fairlead')
    c=side(2.042,10.254,1,.039)
    axis=(X+.626*Y).normalized()
    normal=(-.626*X+Y).normalized()
    up=Z+X*.103
    a.box(c-normal*.073,(.983,.308,1.029),'seam',.043,axes=(axis,normal,up))
    a.box(c+normal*.086,(.967,.067,.986),'rust',.032,axes=(axis,normal,up))
    a.box(c+normal*.128,(.826,.051,.838),'seam',.026,axes=(axis,normal,up))
    for i in [-1,1]:
        for j in [-1,1]:
            b=c+normal*.157+i*axis*.456
            t=c+normal*.157+j*up*.489
            a.tube(b-up*.495,b+up*.495,.051,'steel')
            a.tube(t-axis*.487,t+axis*.487,.056,'steel')
            a.tube(b+j*up*.431,b+j*up*.431+normal*.066,.041,'brass',6)
    c+=normal*.14-up*.117
    for depth,r,col in [(0,.228,'tyre'),(.09,.189,'steel'),(.181,.15,'panel'),(.276,.162,'brass'),(.311,.125,'seam')]:
        a.tube(c+normal*depth,c+normal*(depth+.103),r,col,16)
    fore=ray(876,531,39.59)
    a.tube(fore+X*.326,fore-X*.17,.205,'seam',12)
    a.tube(fore-X*.147,fore-X*.245,.138,'brass',12)
    a.finish()
    a=Part('12   Bower line • three strand mooring')
    end=local(ground(881,701,.052))
    for i in [-1,1]:
        p=c+normal*.329+axis*.143*i
        foot=local(ground(942+10*i,701+4*i,.071))
        q=local(ground(911,703+6*i,.056))
        u=local(ground(890,702+4*i,.057))
        def guide(u,v,t):
            return ray(u+9*i,v+3*i,lerp(pos(p).y,pos(foot).y,t))
        nodes=[p+Z*.096,p+axis*.028*i,guide(1016,552,.13),guide(1005,597,.39),guide(993,640,.628),guide(980,670,.811),guide(964,690,.903),foot,q,u,end+Z*.061*i]
        ps=catmull(nodes,17)
        for pt in ps:pt.z=max(.049,pt.z)
        hawser(a,ps,.064,'rope',True)
    p=fore-X*.205
    ps=catmull([p+Y*.074,p-Z*.42+Y*.135,p-Z*1.683+Y*.104,p-Z*1.848,p-Z*1.709-Y*.099,p-Z*.57-Y*.135,p-Y*.154],22)
    hawser(a,ps,.046,'rope')
    a.finish(True)
def float_ball(a,p,r):
    p=V(p)
    a.sphere(p,r,'buoy',20)
    for k in [1,-1]:
        a.tube(p+Z*r*.93*k,p+Z*r*1.112*k,r*.147,'panel',10)
        a.tube(p+Z*r*.954*k,p+Z*r*1.066*k,r*.163,'vent',10)
    seam=[p+r*.998*(X*cos(i*tau/24)+Y*sin(i*tau/24)) for i in range(25)]
    a.pipe(seam,r*.021,'vent',5)
def fenders():
    a=Part('13   Fender lines • drop loops')
    for d,e,depth,slack in [(7.81,14.11,1.129,1.113),(13.41,17.31,.885,.63)]:
        b=side(d,12,1,.011)-Z*(.011 if d<9 else slack)
        c=side(e,12,1,.012)-Z*slack
        points=[b-Y*.22+Z*.015,b+Z*.056,b+Y*.16]
        for i in range(1,24):
            f=i/24
            points.append(b.lerp(c,f)+Y*(.163+.083*sin(pi*f))-Z*(depth*4*f*(1-f)))
        points.extend([c+Y*.16,c+Z*.067,c-Y*.24])
        hawser(a,catmull(points,6),.045,'rope')
        for p in [b,c]:
            a.tube(p-Y*.087,p+Y*.099,.103,'rust')
            a.tube(p+Y*.072,p+Y*.137,.121,'steel')
    for i,(d,height,r) in enumerate([(17.249,2.489,.367),(18.193,2.463,.36),(24.95,2.558,.369),(25.911,2.554,.361),(27.219,2.491,.357)]):
        p=V((d,4.773 if i<2 else 4.858,height))
        float_ball(a,p,r)
        b=side(17.36 if i<2 else d-.31,10.36 if i<2 else 12,1,.026)
        ps=catmull([b-Y*.131+Z*.082,b+Z*.115,b+Y*.184+Z*.063,p+Z*.735,p+Z*(r+.02)],11)
        hawser(a,ps,.028)
    a.finish(True)

def netting():
    a=Part('14   Drape • knotted trawl nets')
    def net(u,v):
        # Pulled up at the supporting ties, loose between them.
        d=23.091+4.849*u
        folds=cos(u*pi*16+.81*sin(v*pi*2))
        base=side(d,12,1)
        offset=profile(v,[(0,-.681),(.091,-.125),(.161,.096),(.221,.166),(.778,.151),(1,.115)])
        drop=profile(v,[(0,.114),(.091,.125),(.161,.069),(.221,-.076),(.778,-1.631),(1,-2.421)])
        drop+=v**1.33*(.482*cos(u*3*pi+.14)+.247*sin(u*7*pi))
        return base+V((.079*folds+.15*sin(v*pi*2+u*7),offset+.083*folds+.026*cos(u*161+v*6),drop+.042*folds))
    a.loft([[net(i/63,j/15) for i in range(64)] for j in range(16)],'net',True,False,False)
    for i in range(44):
        a.pipe([net(i/43,j/26)+Y*.027 for j in range(27)],rng.uniform(.016,.041),rng.choice(['net','twine','net','seam']),6)
    for j in range(18):
        a.pipe([net(i/63,j/17)+Y*.019 for i in range(64)],.013,'twine' if j%2==0 else 'net',5)
    for i in [.07,.40,.68,.971]:
        a.pipe([net(i,j/41)+Y*.073+Z*max(0,.14-j*.021) for j in range(42)],.03,'rope',7)
    a.finish(True)


def distant_tackle():
    a=Part('15   Stranded trawl • port floats')
    base=roots[1].location
    for d,w,u,v in [(8.9,4.14,353,416),(7.74,4.117,365,416),(2.4,-1.04,440,394),(1.8,-1.37,453,396)]:
        p=ground(u,v,.366)
        float_ball(a,p,.366)
        start=base+distant((d,w,sheer(d)))
        if u>400:
            end=p+Z*.36
            a.pipe(catmull([start,start+V((.568,.934,.141)),start+V((.662,2.24,-1.43)),start.lerp(end,.404)-Z*1.098,start.lerp(end,.73)-Z*.862,end],7),.043,'rope')
        else:
            a.pipe(catmull([start,start+V((.079,-.301,.04)),p+Z*.852,p+Z*.371],8),.042,'rope')
    for i in range(12):
        p=ground(rng.uniform(410,434),rng.uniform(396,404),.126)
        a.sphere(p,rng.uniform(.343,.694),'net',10,(1.241,1.244,.687))
        for k in range(4):
            a.pipe([p-X*(.091*k)+V((cos(j*.349)*.615,sin(j*.349)*.674,.343*sin(j*.698))) for j in range(19)],.039,'twine',5)
    for d in [4.97,8.34,11.33,14.21,16.84,19.19,21.41]:
        p=base+distant((d,width(d),3.61))
        a.tube(p,p-Y*.155,.123,'steel',10)
        a.tube(p-Y*.135,p-Y*.184,.092,'glass',10)
    a.finish(far_only=True)


def weather_paint(palette):
    # Runoff is elongated along gravity. A second, finer noise breaks up chipped paint.
    for name,rust in [('panel',(.25,.103,.051,1.)),('petrol',(.25,.093,.036,1.)),('keel',(.048,.026,.023,1.)),('stripe',(.267,.112,.061,1.)),('cabin',(.322,.139,.073,1.)),('yellow',(.312,.114,.046,1.))]:
        t=palette[name].node_tree; p=t.nodes.get('Principled BSDF'); link=t.links.new
        def node(kind,x,y):
            n=t.nodes.new(kind); n.location=(x,y)
            return n
        tex=next(n for n in t.nodes if n.type=='TEX_COORD')
        tex.location=(-1800,110)
        vec=node('ShaderNodeVectorMath',-1500,930); vec.operation='MULTIPLY'
        vec.inputs[1].default_value=(12.3,12.3,1.27)
        link(tex.outputs['Object'],vec.inputs[0])
        grain=node('ShaderNodeTexNoise',-1250,943)
        grain.inputs['Scale'].default_value=1.1
        grain.inputs['Detail'].default_value=5.1
        grain.inputs['Roughness'].default_value=.59
        link(vec.outputs[0],grain.inputs[0])
        stain=node('ShaderNodeMapRange',-996,950)
        stain.interpolation_type='SMOOTHSTEP'
        link(grain.outputs[0],stain.inputs[0])
        for i,v in enumerate((.578,.74,0,.77 if name not in ['petrol','panel'] else .591),1):
            stain.inputs[i].default_value=v
        mix=node('ShaderNodeMixRGB',-428,930)
        link(stain.outputs[0],mix.inputs[0])
        link(p.inputs[0].links[0].from_socket,mix.inputs[1])
        mix.inputs[2].default_value=rust
        link(mix.outputs[0],p.inputs[0])
    # Light from the navigation instruments and a broken sky glint behind the windscreen.
    t=palette['glass'].node_tree;p=t.nodes.get('Principled BSDF');link=t.links.new
    p.inputs['Coat Weight'].default_value=.78
    p.inputs['Coat Roughness'].default_value=.096
    p.inputs['Emission Color'].default_value=(1,.844,.706,1)
    tex=node('ShaderNodeTexCoord',-2080,-141)
    axis=node('ShaderNodeVectorMath',-1820,268)
    axis.operation='DOT_PRODUCT'
    axis.inputs[1].default_value=(.101*A-.177*B,.101*B+.177*A,1.)
    link(tex.outputs['Object'],axis.inputs[0])
    def op(kind,a,b,x,y):
        n=node('ShaderNodeMath',x,y);n.operation=kind
        if isinstance(a,bpy.types.NodeSocket):link(a,n.inputs[0])
        else:n.inputs[0].default_value=a
        if isinstance(b,bpy.types.NodeSocket):link(b,n.inputs[1])
        else:n.inputs[1].default_value=b
        return n.outputs[0]
    grain=node('ShaderNodeTexNoise',-1770,-180)
    grain.inputs['Scale'].default_value=3.21
    grain.inputs['Detail'].default_value=5.4
    grain.inputs['Roughness'].default_value=.65
    link(tex.outputs['Object'],grain.inputs[0])
    shape=op('SUBTRACT',axis.outputs[1],8.21,-1490,307)
    tilt=op('SUBTRACT',grain.outputs[0],.5,-1489,-9)
    tilt=op('MULTIPLY',tilt,.509,-1268,25)
    w=op('ADD',shape,tilt,-1048,234)
    w=op('ABSOLUTE',w,0,-817,232)
    band=node('ShaderNodeMapRange',-592,218)
    band.interpolation_type='SMOOTHSTEP'
    link(w,band.inputs[0])
    for i,v in enumerate((.008,.167,1.06,.004),1):
        band.inputs[i].default_value=v
    gain=node('ShaderNodeMapRange',-918,-160)
    gain.interpolation_type='SMOOTHSTEP'
    link(grain.outputs[0],gain.inputs[0])
    for i,v in enumerate((.371,.638,.026,.627),1):
        gain.inputs[i].default_value=v
    final=op('MULTIPLY',band.outputs[0],gain.outputs[0],-310,-264)
    link(final,p.inputs['Emission Strength'])

