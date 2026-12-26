import re,hashlib,yaml
O='__WORK__/deliver';T='/mnt/user-data/uploads/projectMusou/musou/Assets/Characters/Player/Animations/Player_Walk.fbx.meta';NAME='Shiori'
g=lambda rel:hashlib.md5(f'musou-character-{NAME}-{rel}'.encode()).hexdigest()
model=open(f'{O}/{NAME}.fbx.meta').read();assert g(f'{NAME}.fbx') in model
hs=lambda t:(t.index('  humanDescription:\n'),t.index('  lastHumanDescriptionAvatarSource:'))
for n in ['Idle','Talk','Walk','Greet','Twirl','Worry','Point']:
    t=open(T).read();rel=f'Animations/{NAME}_{n}.fbx';t=re.sub(r'^guid: .*$','guid: '+g(rel),t,count=1,flags=re.M)
    a,b=hs(t);c,d=hs(model);t=t[:a]+model[c:d]+t[b:]                                  # her own skeleton and T-pose
    t=re.sub(r'(lastHumanDescriptionAvatarSource: \{fileID: 9000000, guid: )\w+',r'\g<1>'+g(f'{NAME}.fbx'),t)
    t=re.sub(r'      name: Walk\n',f'      name: {n}\n',t);iid=int(hashlib.md5(n.encode()).hexdigest()[:15],16);t=re.sub(r'internalID: -?\d+',f'internalID: {iid}',t,count=1)
    t=re.sub(r'lastFrame: \d+',f'lastFrame: {40 if n=="Walk" else 120}',t)
    a=t.index('      curves:\n');b=t.index('      events: []',a);t=t[:a]+'      curves: []\n'+t[b:]
    t=t.replace('autoGenerateAvatarMappingIfUnspecified: 1','autoGenerateAvatarMappingIfUnspecified: 0')
    y=yaml.safe_load(t)['ModelImporter'];ca=y['animations']['clipAnimations'][0];print(n,ca['name'],ca['firstFrame'],ca['lastFrame'],ca['loopTime'],ca['maskType'],len(y['humanDescription']['human']),y['animationType'],y['avatarSetup']);open(f'{O}/{rel}.meta','w').write(t)
f=open('__WORK__/templates/folder.meta').read();open(f'{O}/Animations.meta','w').write(re.sub(r'^guid: .*$','guid: '+g('Animations'),f,flags=re.M));open(f'{O}/../Shiori.folder.meta','w').write(re.sub(r'^guid: .*$','guid: '+g('folder'),f,flags=re.M))
# a Humanoid clip keeps only the human bones unless every extra transform is switched on in the mask
import bpy,importlib,addon_utils
pf=importlib.import_module([x for x in addon_utils.modules() if x.__name__.endswith('io_scene_fbx')][0].__name__+'.parse_fbx')
for n in ['Idle','Talk','Walk','Greet','Twirl','Worry','Point']:
    p=f'{O}/Animations/{NAME}_{n}.fbx';r,_=pf.parse(p);ob=[e for e in r.elems if e.id==b'Objects'][0];co=[e for e in r.elems if e.id==b'Connections'][0];N={e.props[0]:e.props[1].split(b'\x00')[0].decode() for e in ob.elems if e.id==b'Model'};par={e.props[1]:e.props[2] for e in co.elems if e.props[0]==b'OO' and e.props[1] in N}
    def path(i): q=par.get(i,0);return (path(q)+'/' if q in N else '')+N[i]
    P=['']+sorted(path(i) for i in N);t=open(p+'.meta').read();assert '      transformMask: []\n      maskType: 3\n' in t
    t=t.replace('      transformMask: []\n      maskType: 3\n','      transformMask:\n'+''.join(f'      - path: {q}\n        weight: 1\n' for q in P)+'      maskType: 0\n');yaml.safe_load(t);open(p+'.meta','w').write(t)
print('mask',len(P),P[1:4])
