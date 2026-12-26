// Разводчик: сетка, ходы по 45°, каждая дорожка занимает клетки. Вход: W H, клетки (0 свободно, -1 стена, n площадка цепи n), сети x0 y0 x1 y1 id.
#include <cstdio>
#include <vector>
#include <queue>
#include <cstdlib>
#include <cmath>
#include <algorithm>
using namespace std;
int W,H; vector<int> g; 
int dx[8]={1,1,0,-1,-1,-1,0,1}, dy[8]={0,1,1,1,0,-1,-1,-1};
int main(){
  int N; if(scanf("%d %d %d",&W,&H,&N)!=3) return 1; g.resize(W*H); for(auto&v:g) if(scanf("%d",&v)!=1) return 1;
  vector<float> best(W*H*8); vector<int> from(W*H*8); vector<int> stamp(W*H*8,-1);
  for(int n=0;n<N;n++){
    int x0,y0,x1,y1,id,lim; if(scanf("%d %d %d %d %d %d",&x0,&y0,&x1,&y1,&id,&lim)!=6) return 1;
    priority_queue<pair<float,int>,vector<pair<float,int>>,greater<pair<float,int>>> q;
    auto est=[&](int x,int y){int a=abs(x-x1),b=abs(y-y1);return max(a,b)+0.414f*min(a,b);};
    for(int d=0;d<8;d++){int s=(y0*W+x0)*8+d;best[s]=0;stamp[s]=n;from[s]=-1;q.push({est(x0,y0),s});}
    int goal=-1,count=0;
    while(!q.empty()){
      auto [f,s]=q.top();q.pop(); int d=s&7,c=s>>3,x=c%W,y=c/W; float b=best[s]; if(f>b+est(x,y)+0.001f) continue;
      if(x==x1&&y==y1){goal=s;break;} if(++count>lim) break;
      for(int t=-1;t<=1;t++){int e=(d+t+8)&7,nx=x+dx[e],ny=y+dy[e]; if(nx<1||ny<1||nx>=W-1||ny>=H-1) continue;
        int v=g[ny*W+nx]; if(v!=0&&v!=id) continue;
        if(e&1){int p=g[y*W+nx],r=g[ny*W+x]; if((p!=0&&p!=id)||(r!=0&&r!=id)) continue;}
        float w=(e&1?1.414f:1.f)+(t?0.7f:0.f); int ns=(ny*W+nx)*8+e; float nb=b+w;
        if(stamp[ns]!=n||nb<best[ns]-1e-4f){stamp[ns]=n;best[ns]=nb;from[ns]=s;q.push({nb+est(nx,ny),ns});}
      }
    }
    if(goal<0){printf("0\n");continue;}
    vector<int> path; for(int s=goal;s>=0;s=from[s]) path.push_back(s>>3);
    for(int c:path) if(g[c]==0) g[c]=id;
    printf("%zu",path.size()); for(int c:path) printf(" %d %d",c%W,c/W); printf("\n");
  }
}
