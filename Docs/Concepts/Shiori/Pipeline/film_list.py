"""list of frames for filming in Unity (ShioriFilm.cs reads it from Temp/shiori_film.txt)
clip <name> <frame> <seconds> <camera yaw> <camera pitch> <shape=percent;...>
face Face <frame> <head pitch> <roll> <yaw> <eyes yaw> <eyes pitch> <shape=percent;...>"""
import pickle,re,sys,numpy as np
W0='__WORK__';OUT=sys.argv[1] if len(sys.argv)>1 else W0+'/film.txt'
CAM=dict(Idle=(18,6),Talk=(-24,6),Walk=(38,7),Greet=(-14,6),Twirl=(10,7),Worry=(16,4),Point=(6,6));L=[]
sh=lambda f:';'.join(f'{k}={float(np.clip(v,0,1))*100:.1f}' for k,v in f.items() if v>.004)
for n,(y,p) in CAM.items():
    W,F=pickle.load(open(f'{W0}/clip_{n}.pkl','rb'))
    for t in range(0,120,2): L.append(f'clip {n} {t:03d} {t/30:.5f} {y} {p} {sh(F[t])}')
W,F=pickle.load(open(f'{W0}/clip_Idle.pkl','rb'))
for i in range(60): L.append(f'clip Turn {i*2:03d} {4/30:.5f} {i*6} 6 {sh(F[4])}')
src=open(W0+'/face_film.py').read();a=src.index("E=[('спокойна'");b=src.index("os.makedirs('film/Face'");LR=lambda n,v=1.:{n+'_L':v,n+'_R':v};ns=dict(LR=LR);exec(src[a:b],ns);E=ns['E'];TW=5;n=0;LB=[]
for i,(ti,fr,s,hd,ey) in enumerate(E):
    p=E[i-1]
    for f in range(fr+TW-1):
        w=min(1,(f+1)/TW);w=w*w*(3-2*w);G={k:p[2].get(k,0)*(1-w)+s.get(k,0)*w for k in set(p[2])|set(s)};h=np.array(p[3])*(1-w)+np.array(hd)*w;e=np.array(p[4])*(1-w)+np.array(ey)*w
        if ti=='моргает': b_=[0,.5,1,1,.6,.2,0,0,0,0,0,0][min(f,11)];G={**E[0][2],**LR('Blink',b_)}
        if p[0]=='моргает' and f<TW: G={k:v for k,v in G.items() if not k.startswith('Blink')}
        L.append(f'face Face {n:03d} {h[0]:.2f} {h[1]:.2f} {h[2]:.2f} {e[0]:.2f} {e[1]:.2f} {sh(G)}');LB.append(ti);n+=1
open(OUT,'w').write('\n'.join(L));pickle.dump(LB,open(W0+'/film/face_labels.pkl','wb'));print(len(L),n)
