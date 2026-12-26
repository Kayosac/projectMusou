import sys;sys.path.insert(0,'__WORK__')
import armature as A;from lib import *;import bpy,pickle,numpy as np,os
from mathutils import Vector
from posecheck import basis
from clips import *
M,obs,ao,nmap=A.setup();H=A.SC;rest={b:ao.data.bones[nmap[b]].matrix_local.copy() for b in nmap}
s,cam=scene(spp=10,world=(.90,.90,.94),sun=1.7);s.cycles.use_denoising=True;s.render.image_settings.file_format='JPEG';s.render.image_settings.quality=95
import cv2
_S=1024;_m=np.zeros((_S,_S),np.float32);_R=M['R']
for _k,_v in dict(eye=.20,teethU=.62,teethL=.62,tongue=.50,cavity=.55).items(): _x,_y,_w,_h=_R[_k];_m[int((1-_y-_h)*_S):int((1-_y)*_S),int(_x*_S):int((_x+_w)*_S)]=_v
cv2.imwrite('__WORK__/tx_face_emit.png',(_m*255).astype(np.uint8));_mt=obs['Face'].data.materials[0];_nt=_mt.node_tree;_b=_nt.nodes['Principled BSDF'];_t=_nt.nodes.new('ShaderNodeTexImage');_t.image=bpy.data.images.load('__WORK__/tx_face_emit.png');_t.image.colorspace_settings.name='Non-Color'
_c=[l.from_socket for l in _nt.links if l.to_socket==_b.inputs['Base Color']][0];_nt.links.new(_c,_b.inputs['Emission Color']);_nt.links.new(_t.outputs[0],_b.inputs['Emission Strength'])
PART=int(sys.argv[1]);kb=obs['Face'].data.shape_keys.key_blocks;LR=lambda n,v=1.:{n+'_L':v,n+'_R':v}
# (title, frames, shapes, head pitch/roll/yaw, eyes)
E=[('спокойна',12,{'Mouth_Smile':.15},(0,0,0),(0,0)),('моргает',7,LR('Blink'),(1,0,0),(0,0)),('улыбка',13,{'Mouth_Smile':1.,**LR('BrowUp',.3),**LR('LidLowerUp',.35)},(-1,-4,3),(0,0)),
 ('радость',15,{**LR('EyeJoy'),'Mouth_Grin':1.,**LR('BrowUp',.5),'Blush':1.},(-3,6,-3),(0,0)),('смущение',15,{'Blush':1.,'BrowSad':.8,**LR('EyeHalf',.45),'Mouth_Pout':.8},(7,-6,9),(-9,-5)),
 ('удивление',14,{**LR('EyeWide'),**LR('BrowUp'),'Mouth_O':.75,'IrisSmall':.45},(-4,0,0),(0,0)),('грусть',15,{'BrowSad':1.,**LR('EyeHalf',.35),'Mouth_Frown':1.},(8,3,-7),(4,-7)),
 ('строгая',15,{**LR('EyeAngry',.85),'BrowAngry':1.,'Mouth_Frown':.45},(3,0,6),(0,0)),('подмигнула',12,{'EyeJoy_L':1.,'Mouth_Smirk_L':.6,'Mouth_Smile':.6,'BrowUp_R':.6},(-1,-7,-4),(0,0))]
V=[('говорит: А',6,{'Mouth_A':1.}),('говорит: И',6,{'Mouth_I':1.}),('говорит: У',6,{'Mouth_U':1.}),('говорит: Э',6,{'Mouth_E':1.}),('говорит: О',7,{'Mouth_O':1.})]
E+= [(a,b,{**c,**LR('BrowUp',.25)},(1.5*(-1)**i,1,-2+1.5*i),(0,0)) for i,(a,b,c) in enumerate(V)]
os.makedirs('film/Face',exist_ok=True);n=0;LB=[];TW=5;sw=Sway();base=dict(CL);prevW=None
for i,(ti,fr,sh,hd,ey) in enumerate(E):
    p=E[i-1]
    for f in range(fr+TW-1):
        w=min(1,(f+1)/TW);w=w*w*(3-2*w);F={k:p[2].get(k,0)*(1-w)+sh.get(k,0)*w for k in set(p[2])|set(sh)};h=np.array(p[3])*(1-w)+np.array(hd)*w;e=np.array(p[4])*(1-w)+np.array(ey)*w
        if ti=='моргает': b_=[0,.5,1,1,.6,.2,0,0,0,0,0,0][min(f,11)];F={**{k:v*(1-0) for k,v in E[0][2].items()},**LR('Blink',b_)}
        if p[0]=='моргает' and f<TW: F={k:v for k,v in F.items() if not k.startswith('Blink')}
        W=solve(turn=body((1+.4*np.sin(n/9),0,0),h,(0,0,0),(1,1),np.sin(n/9)),feet=feet(),hands={'Left':CL['L'],'Right':CL['R']},curl={'Left':{'*':24},'Right':{'*':20}},eyes=e)
        S=sw.run(prevW or W,W,prevW is None);S=sw.run(W,W);prevW=W;W=dict(W);W.update(S);basis(rest,ao,nmap,W,H)
        for k in kb[1:]: k.value=float(np.clip(F.get(k.name,0),0,1))
        if n%2==PART: shot(f'__WORK__/film/Face/{n:03d}.jpg',(0,-.05*H,.875*H),.245*H,-8,1,res=(520,520),dist=5)
        LB.append(ti);n+=1
pickle.dump(LB,open('film/face_labels.pkl','wb'));print('frames',n)
