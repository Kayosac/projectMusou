"""Unity side: .meta of the model (explicit Humanoid mapping without a jaw + straight T-pose), textures and materials.
python3 unity.py [folder of the character already in the project]   - with a folder every GUID is taken from there, nothing loses its links"""
import sys;sys.path.insert(0,'__WORK__')
import re,os,hashlib,math,numpy as np
from char import NAME
O='__WORK__/deliver';T='__WORK__/templates';old=sys.argv[1] if len(sys.argv)>1 else None
def guid(rel):
    if old and os.path.exists(f'{old}/{rel}.meta'): return re.search(r'^guid: (\w+)',open(f'{old}/{rel}.meta').read(),re.M).group(1)
    return hashlib.md5(f'musou-character-{NAME}-{rel}'.encode()).hexdigest()
def put(rel,text): os.makedirs(os.path.dirname(f'{O}/{rel}') or '.',exist_ok=True);open(f'{O}/{rel}','w').write(text)
def meta(rel,tpl): put(rel+'.meta',re.sub(r'^guid: .*$','guid: '+guid(rel),open(f'{T}/{tpl}').read(),flags=re.M))
X=f'Textures/{NAME}_'
for n,t in(('Body_BaseColor','color'),('Face_BaseColor','color'),('Body_Normal','normal'),('Body_Mask','mask'),('Face_Mask','mask')): meta(f'{X}{n}.png',t+'.png.meta')
meta('Textures','folder.meta')
for k,tx in(('Body',dict(_BaseColorMap='Body_BaseColor',_MainTex='Body_BaseColor',_MaskMap='Body_Mask',_NormalMap='Body_Normal')),('Face',dict(_BaseColorMap='Face_BaseColor',_MainTex='Face_BaseColor',_MaskMap='Face_Mask'))):
    t=open(f'{T}/{k.lower()}.mat').read();t=re.sub(r'm_Name: \S+',f'm_Name: {NAME}_{k}',t,count=1)
    for slot,n in tx.items():
        t,c=re.subn(r'(- '+slot+r':\n\s+m_Texture: \{fileID: 2800000, guid: )\w+',r'\g<1>'+guid(f'{X}{n}.png'),t);assert c==1,slot
    put(f'{NAME}_{k}.mat',t);meta(f'{NAME}_{k}.mat','material.mat.meta')
# ------------------------------------------------ nodes of the FBX, in Unity axes (Bake Axis Conversion is off)
import bpy,importlib,addon_utils
pf=importlib.import_module([x for x in addon_utils.modules() if x.__name__.endswith('io_scene_fbx')][0].__name__+'.parse_fbx')
r,_=pf.parse(f'{O}/{NAME}.fbx');ob=[e for e in r.elems if e.id==b'Objects'][0];co=[e for e in r.elems if e.id==b'Connections'][0];N={}
for e in ob.elems:
    if e.id!=b'Model': continue
    pr={q.props[0].decode():[float(v) for v in q.props[4:7]] for p in e.elems if p.id==b'Properties70' for q in p.elems if q.props[0].startswith(b'Lcl')}
    N[e.props[0]]=(e.props[1].split(b'\x00')[0].decode(),pr.get('Lcl Translation',[0,0,0]),pr.get('Lcl Rotation',[0,0,0]))
par={};kids={}
for e in co.elems:
    if e.props[0]==b'OO' and e.props[1] in N and (e.props[2] in N or e.props[2]==0): par[e.props[1]]=e.props[2];kids.setdefault(e.props[2],[]).append(e.props[1])
def rx(i,d): c,s=math.cos(math.radians(d)),math.sin(math.radians(d));m=np.eye(3);j,k=(i+1)%3,(i+2)%3;m[j,j]=m[k,k]=c;m[k,j]=s;m[j,k]=-s;return m
S=np.diag([-1.,1,1])                                    # FBX is right-handed, Unity left-handed: x changes sign
def local(n): _,p,r=N[n];return S@(rx(2,r[2])@rx(1,r[1])@rx(0,r[0]))@S,np.array([-p[0],p[1],p[2]])
def quat(m):
    K=np.array([[m[0,0]-m[1,1]-m[2,2],0,0,0],[m[0,1]+m[1,0],m[1,1]-m[0,0]-m[2,2],0,0],[m[0,2]+m[2,0],m[1,2]+m[2,1],m[2,2]-m[0,0]-m[1,1],0],[m[2,1]-m[1,2],m[0,2]-m[2,0],m[1,0]-m[0,1],m[0,0]+m[1,1]+m[2,2]]])/3
    q=np.linalg.eigh(K)[1][:,-1];return q if q[3]>=0 else -q
# straight T-pose for the avatar only: arms and four fingers along X, palms down, legs straight down; positions, thumbs and feet as they are
LEFT=np.array([[0,-1,0],[0,0,-1],[1,0,0]],float);RIGHT=np.array([[0,1,0],[0,0,-1],[-1,0,0]],float)
rows=[(f'{NAME}(Clone)','',np.zeros(3),np.array([0,0,0,1.]))];lean=[]
def walk(n,pn,RW,NW):
    m,p=local(n);nm=N[n][0];s=nm.replace('mixamorig:','');rw=RW@m;nw=NW@m
    g=re.fullmatch(r'(Left|Right)(Arm|ForeArm|Hand|Hand(Index|Middle|Ring|Pinky)[1-4])',s)
    if g: new=LEFT if g.group(1)=='Left' else RIGHT;lean.append((s,math.degrees(math.acos(np.clip(rw[:,1]@new[:,1],-1,1)))));nw=new
    if re.fullmatch(r'(Left|Right)(UpLeg|Leg)',s): y=np.array([0,-1.,0]);x=rw[:,0]-y*(rw[:,0]@y);x/=np.linalg.norm(x);lean.append((s,math.degrees(math.acos(np.clip(rw[:,1]@y,-1,1)))));nw=np.stack([x,y,np.cross(x,y)],1)
    if re.fullmatch(r'(Left|Right)Foot',s): nw=rw
    assert abs(np.linalg.det(nw)-1)<1e-4,nm
    rows.append((nm,pn,p,quat(NW.T@nw)))
    for k in sorted(kids.get(n,[]),key=lambda i:N[i][0]): walk(k,nm,rw,nw)
for n in sorted(kids[0],key=lambda i:N[i][0]): walk(n,f'{NAME}(Clone)',np.eye(3),np.eye(3))
print('straightened, degrees:',[(a,round(b,1)) for a,b in lean if a.startswith('Left')])
f=lambda v:(format(float(v),'.8f').rstrip('0').rstrip('.') if abs(v)>5e-9 else '0').replace('-0.00000000','0')
sk=''.join(f'    - name: {n}\n      parentName: {p}\n      position: {{x: {f(a[0])}, y: {f(a[1])}, z: {f(a[2])}}}\n      rotation: {{x: {f(q[0])}, y: {f(q[1])}, z: {f(q[2])}, w: {f(q[3])}}}\n      scale: {{x: 1, y: 1, z: 1}}\n' for n,p,a,q in rows)
t=open(f'{T}/model.fbx.meta').read();t=re.sub(r'^guid: .*$','guid: '+guid(f'{NAME}.fbx'),t,flags=re.M)
t=t.replace('RedJacket_Body',f'{NAME}_Body').replace('RedJacket_Face',f'{NAME}_Face')
for k in('Body','Face'): t,c=re.subn(r'(name: '+f'{NAME}_{k}'+r'\n\s+second: \{fileID: 2100000, guid: )\w+',r'\g<1>'+guid(f'{NAME}_{k}.mat'),t);assert c==1
a=t.index('    skeleton:\n')+len('    skeleton:\n');b=t.index('    armTwist',a);t=t[:a]+sk+t[b:]
have={r_[0] for r_ in rows};miss=[x for x in re.findall(r'- boneName: (\S+)',t) if x not in have];assert not miss,('human bones missing in the model',miss)
assert 'humanName: Jaw' not in t and 'bakeAxisConversion: 0' in t and 'autoGenerateAvatarMappingIfUnspecified: 0' in t and 'importBlendShapes: 1' in t
t=t.replace('blendShapeNormalImportMode: 1','blendShapeNormalImportMode: 2')      # recalculated shape normals break the face shadow
put(f'{NAME}.fbx.meta',t);import yaml;d=yaml.safe_load(t)['ModelImporter']['humanDescription'];print('human',len(d['human']),'skeleton',len(d['skeleton']))
