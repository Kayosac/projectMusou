#include <math.h>
#include <string.h>
// uv tris: n*6 floats in pixels; out id (int32, -1), b (float w*h*2)
void ras(int n,const float*t,int W,int H,int*id,float*b,float ex){
 for(int i=0;i<n;i++){const float*p=t+6*i;float x0=p[0],y0=p[1],x1=p[2],y1=p[3],x2=p[4],y2=p[5];
  float d=(x1-x0)*(y2-y0)-(x2-x0)*(y1-y0);if(fabsf(d)<1e-9f)continue;
  int a=(int)floorf(fminf(x0,fminf(x1,x2))-1),c=(int)ceilf(fmaxf(x0,fmaxf(x1,x2))+1),e=(int)floorf(fminf(y0,fminf(y1,y2))-1),g=(int)ceilf(fmaxf(y0,fmaxf(y1,y2))+1);
  if(a<0)a=0;if(e<0)e=0;if(c>=W)c=W-1;if(g>=H)g=H-1;
  float l0=sqrtf((x2-x1)*(x2-x1)+(y2-y1)*(y2-y1))/fabsf(d)*ex,l1=sqrtf((x2-x0)*(x2-x0)+(y2-y0)*(y2-y0))/fabsf(d)*ex,l2=sqrtf((x1-x0)*(x1-x0)+(y1-y0)*(y1-y0))/fabsf(d)*ex;
  for(int y=e;y<=g;y++)for(int x=a;x<=c;x++){float px=x+.5f,py=y+.5f;
   float u=((px-x0)*(y2-y0)-(x2-x0)*(py-y0))/d,v=((x1-x0)*(py-y0)-(px-x0)*(y1-y0))/d,w=1-u-v;
   if(w>=-l0&&u>=-l1&&v>=-l2){long k=(long)y*W+x;int in=(w>=0&&u>=0&&v>=0);if(id[k]<0||in){id[k]=i;b[2*k]=u;b[2*k+1]=v;}}}}}
