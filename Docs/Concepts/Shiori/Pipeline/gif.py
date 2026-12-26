"""gifs for the author: moves (8 cells) and face"""
import cv2,numpy as np,pickle,os,subprocess
from PIL import Image,ImageDraw,ImageFont
D='__WORK__/film';FN='/usr/share/fonts/truetype/dejavu/DejaVuSans-Bold.ttf'
def label(im,t,sz=17):
    h=sz+17;o=np.vstack([im,np.full((h,im.shape[1],3),(74,80,96),np.uint8)]);p=Image.fromarray(o);d=ImageDraw.Draw(p);f=ImageFont.truetype(FN,sz);w=d.textlength(t,font=f);d.text(((im.shape[1]-w)/2,im.shape[0]+6),t,font=f,fill=(255,255,255));return np.array(p)
def palette(frames,k,out):
    """colours are shared out by saturation, so that small bright things (eyes, headset) keep theirs"""
    rng=np.random.default_rng(1);P=[]
    for f in frames[::max(1,len(frames)//24)]:
        q=f.reshape(-1,3);sat=q.max(1).astype(int)-q.min(1);w=1+(sat/22.)**2.2;pk=(q[:,0].astype(int)-q[:,1]>55);w=w*np.where(pk,14,1);P.append(q[rng.choice(len(q),4200,p=w/w.sum())])
    P=np.vstack(P).astype(np.float32);_,_,c=cv2.kmeans(P,k,None,(3,30,.3),2,cv2.KMEANS_PP_CENTERS);c=np.clip(c+.5,0,255).astype(np.uint8);c=np.vstack([c,np.repeat(c[-1:],256-len(c),0)]).reshape(16,16,3);cv2.imwrite(out,cv2.cvtColor(c,cv2.COLOR_RGB2BGR))
rd=lambda p:cv2.cvtColor(cv2.imread(p),cv2.COLOR_BGR2RGB)
def gif(frames,out,fps,colors=200):
    os.makedirs('/tmp/gf',exist_ok=True)
    for f in os.listdir('/tmp/gf'): os.remove('/tmp/gf/'+f)
    for i,f in enumerate(frames): cv2.imwrite(f'/tmp/gf/{i:04d}.png',cv2.cvtColor(f,cv2.COLOR_RGB2BGR),[cv2.IMWRITE_PNG_COMPRESSION,1])
    palette(frames,colors,'/tmp/pal.png');subprocess.run(['ffmpeg','-y','-loglevel','error','-framerate',str(fps),'-i','/tmp/gf/%04d.png','-i','/tmp/pal.png','-lavfi','paletteuse=dither=bayer:bayer_scale=4:diff_mode=rectangle','-loop','0',out],check=True);print(out,os.path.getsize(out)/1e6,'MB')
if __name__=='__main__':
    import sys
    if 'moves' in sys.argv:
        C=[('Turn','круговой обзор'),('Idle','покой'),('Talk','говорит в гарнитуру'),('Walk','ходьба'),('Greet','привет и поклон'),('Twirl','поворот'),('Worry','вина и тревога'),('Point','показывает маршрут')];fr=[]
        for t in range(0,120,2):
            I=[]
            for n,l in C: im=rd(f'{D}/{n}/{t:03d}.jpg');im=im[4:504,8:412] if n!='Twirl' else im[4:504,8:412];im=cv2.resize(im,(310,384),interpolation=cv2.INTER_AREA);I.append(label(im,l,14))
            fr.append(np.vstack([np.hstack(I[:4]),np.hstack(I[4:])]))
        gif(fr,'/mnt/user-data/outputs/Shiori_moves.gif',15,254);cv2.imwrite('__WORK__/out/moves.jpg',cv2.cvtColor(fr[22],cv2.COLOR_RGB2BGR))
    if 'face' in sys.argv:
        L=pickle.load(open(f'{D}/face_labels.pkl','rb'));fr=[label(rd(f'{D}/Face/{i:03d}.jpg'),l,20) for i,l in enumerate(L)];gif(fr,'/mnt/user-data/outputs/Shiori_face.gif',15,254)
