import torch,torch.nn as nn,torch.nn.functional as F,cv2,numpy as np,time
torch.set_num_threads(2)
class RDB(nn.Module):
    def __init__(s,nf=64,gc=32):
        super().__init__()
        for i in range(5): setattr(s,f'conv{i+1}',nn.Conv2d(nf+i*gc,gc if i<4 else nf,3,1,1))
    def forward(s,x):
        f=[x]
        for i in range(4): f.append(F.leaky_relu(getattr(s,f'conv{i+1}')(torch.cat(f,1)),.2))
        return s.conv5(torch.cat(f,1))*.2+x
class RRDB(nn.Module):
    def __init__(s): super().__init__();s.rdb1=RDB();s.rdb2=RDB();s.rdb3=RDB()
    def forward(s,x): return s.rdb3(s.rdb2(s.rdb1(x)))*.2+x
class Net(nn.Module):
    def __init__(s):
        super().__init__();s.conv_first=nn.Conv2d(3,64,3,1,1);s.body=nn.Sequential(*[RRDB() for _ in range(6)])
        for n in('conv_body','conv_up1','conv_up2','conv_hr'): setattr(s,n,nn.Conv2d(64,64,3,1,1))
        s.conv_last=nn.Conv2d(64,3,3,1,1)
    def forward(s,x):
        f=s.conv_first(x);f=f+s.conv_body(s.body(f));l=lambda y:F.leaky_relu(y,.2)
        f=l(s.conv_up1(F.interpolate(f,scale_factor=2)));f=l(s.conv_up2(F.interpolate(f,scale_factor=2)))
        return s.conv_last(l(s.conv_hr(f)))
n=Net();n.load_state_dict(torch.load('dl/anime6b.pth',weights_only=True)['params_ema']);n.eval()
im=cv2.imread('raw/tex/base.jpg')[:,:,::-1].astype(np.float32)/255
P=12;T=128;H=im.shape[0]           # 1024 or 2048, square
assert im.shape[1]==H and H%T==0,im.shape
x=np.pad(im,((P,P),(P,P),(0,0)),'reflect');out=np.zeros((4*H,4*H,3),np.uint8);t=time.time()
with torch.inference_mode():
    for i in range(0,H,T):
        for j in range(0,H,T):
            c=torch.from_numpy(x[i:i+T+2*P,j:j+T+2*P].transpose(2,0,1).copy())[None]
            o=n(c)[0].clamp(0,1).numpy().transpose(1,2,0)[4*P:-4*P,4*P:-4*P]
            out[i*4:(i+T)*4,j*4:(j+T)*4]=(o*255+.5).astype(np.uint8)
        print(i,time.time()-t,flush=True)
if H!=1024: out=cv2.resize(out,(4096,4096),interpolation=cv2.INTER_AREA)      # every later step expects 4096
cv2.imwrite('up_base.png',out[:,:,::-1])
