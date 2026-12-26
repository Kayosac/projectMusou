// Лист карточки эффекта: материал по редкости, рисунок с настоящим светом, свечение. Всё считается здесь, постобработка не нужна.
// Два слоя цвета. _Base это палитра интерфейса или цвет эффекта, ею покрашен сам лист. _Tone это цвет эффекта: рисунок, свет, знак, ореол.
// Координаты в точках карточки шириной 470: x вправо от левого края, y вверх от нижнего. Рисунок вылезает за край, поэтому лист больше карточки на поля PAD.
// Ведёт CardPaint.cs. Лежит в Resources, чтобы попал в сборку. Слои рисунка: Resources/Cards, как их снять, см. claude/musou-ui.md.
Shader "Musou/Card Paint"
{
    Properties
    {
        [PerRendererData] _MainTex("Texture", 2D) = "white" {}
        [NoScaleOffset] _LayerA("Рельеф xy, тушь, силуэт", 2D) = "black" {}
        [NoScaleOffset] _LayerB("Тон, тень в складках, глубина, можно ли за край", 2D) = "black" {}
        [NoScaleOffset] _LayerC("Своё у каждого эффекта", 2D) = "black" {}
        [NoScaleOffset] _Signs("Знаки", 2D) = "black" {}
    }
    SubShader
    {
        Tags { "Queue" = "Transparent" "IgnoreProjector" = "True" "RenderType" = "Transparent" "PreviewType" = "Plane" }
        Cull Off
        Lighting Off
        ZWrite Off
        ZTest Always
        Blend One OneMinusSrcAlpha
        Pass
        {
            Name "CardPaint"
            CGPROGRAM
            #pragma vertex Vert
            #pragma fragment Frag
            #pragma target 4.5
            #pragma multi_compile_local_fragment FX_PLAIN FX_LIGHTNING FX_ICE FX_SPIKES FX_FIRE FX_BOMB FX_MINES FX_VORTEX FX_RIOT FX_BALL FX_VOLLEY FX_STARS FX_ECHO
            #include "UnityCG.cginc"

sampler2D _LayerA,_LayerB,_LayerC,_Signs;
float _Clock,_On,_High,_Flash,_Pulse,_Kind,_Segs,_Tears; float4 _Hand,_Cell,_Slice;
float4 _Base[6],_Tone[6],_Seg[56],_Wide[56],_Lamp[5],_Tear[8]; // цвета: светлый, средний, тёмный, чёрный, раскалённый, свечение

static float3 CREAM,RED,DEEP,BLACK,HOT,FIRE; static float gLod,gPx; // gPx: сколько точек карточки в точке экрана
void Sheet(){CREAM=_Base[0].rgb;RED=_Base[1].rgb;DEEP=_Base[2].rgb;BLACK=_Base[3].rgb;HOT=_Base[4].rgb;FIRE=_Base[5].rgb;}
void Paint(){CREAM=_Tone[0].rgb;RED=_Tone[1].rgb;DEEP=_Tone[2].rgb;BLACK=_Tone[3].rgb;HOT=_Tone[4].rgb;FIRE=_Tone[5].rgb;}
float Sq(float x){return x*x;}
float Sign(float2 p,float2 at,float size,float lod){float2 u=(p-at)/size+.5;float b=step(0.,u.x)*step(u.x,1.)*step(0.,u.y)*step(u.y,1.);return tex2Dlod(_Signs,float4(_Cell.xy+clamp(u,.01,.99)*_Cell.zw,0.,lod)).r*b;}
float h1(float n){return frac(sin(n*127.1)*43758.5453);} float h2(float2 p){p=frac(p*float2(.1031,.1030));p+=dot(p,p.yx+33.33);return frac((p.x+p.y)*p.x*1.7);} float2 h22(float2 p){return float2(h2(p),h2(p+17.31));}
float vn(float2 p){float2 i=floor(p),f=frac(p);f=f*f*(3.-2.*f);return lerp(lerp(h2(i),h2(i+float2(1,0)),f.x),lerp(h2(i+float2(0,1)),h2(i+float2(1,1)),f.x),f.y);}
float fbm(float2 p){float s=0.,a=.5;for(int i=0;i<4;i++){s+=a*vn(p);p=float2(1.6*p.x-1.2*p.y,1.2*p.x+1.6*p.y)+3.1;a*=.5;}return s;}
float seg(float2 p,float4 s,out float t){float2 a=p-s.xy,b=s.zw-s.xy;t=clamp(dot(a,b)/max(dot(b,b),1e-3),0.,1.);return length(a-b*t);}
float2 uvA(float2 p){return float2((p.x+70.)/610.,(350.-p.y)/400.);} 
float4 G(sampler2D s,float2 u){float4 q=tex2Dlod(s,float4(clamp(u.x,.0012,.9988),clamp(1.-u.y,.0012,.9988),0.,gLod));float b=step(0.,u.x)*step(u.x,1.)*step(0.,u.y)*step(u.y,1.);return q*b;}
float dots(float2 p,float s){p=float2(p.x-p.y,p.x+p.y)*.7071/s;float2 f=frac(p)-.5;return .5-length(f);}
float3 ramp(float v){float w=clamp(.026*gPx,.006,.045);float3 c=lerp(BLACK,DEEP,smoothstep(.15-w,.15+w,v));c=lerp(c,RED,smoothstep(.31-w,.31+w,v));c=lerp(c,CREAM,smoothstep(.52-w,.52+w,v));return lerp(c,HOT,smoothstep(.95,1.15,v));}
float3 nrm(float2 e){float2 n=e*2.-1.;return float3(n,sqrt(max(1.-dot(n,n),.02)));}

// ---------- лист: у каждой редкости свой материал ----------
static float gR,calm; // блеск листа, чтобы светилась и кромка
float3 sheet(float2 p,float k){
  float2 d=p-_Hand.xy;float s=dot(d,normalize(float2(.62,-.78)));float r=length(d);float ed=min(min(p.x,470.-p.x),min(p.y,_High-p.y));float3 c;gR=exp(-r*r/52000.);calm=smoothstep(lerp(262.,338.,_On),lerp(300.,378.,_On),_High-p.y)+smoothstep(385.,450.,p.x)*.7;calm=lerp(.34,1.,clamp(calm,0.,1.));k*=lerp(.62,1.,calm);
  if(_Kind==0){ // сатин: мягкая широкая полоса света едет за рукой
    float b=exp(-s*s/9800.),b2=exp(-Sq(s-150.)/900.);float g=vn(p*float2(.9,.12))*.5+vn(p*1.7)*.5;
    c=lerp(RED*.86,RED,.55+.45*b);c+=(CREAM-RED)*(b*.20+b2*.13)*(.75+.5*g);c=lerp(c,lerp(_Tone[1].rgb,_Tone[0].rgb,.35+.4*b),k*(.16+.42*b+.3*b2));}
  else if(_Kind==1){ // фольга: мятый металл, каждая складка ловит свет сама
    float2 q=p/11.;float2 i=floor(q),f=frac(q);float m1=9.,m2=9.;float2 id=i;for(int y=-1;y<=1;y++)for(int x=-1;x<=1;x++){float2 g=float2(x,y),w=g+h22(i+g)-f;float e=dot(w,w);if(e<m1){m2=m1;m1=e;id=i+g;}else if(e<m2)m2=e;}
    float2 tl=(h22(id+3.7)-.5)*.62;float3 n=normalize(float3(tl+float2(vn(p*.05)-.5,vn(p*.05+9.)-.5)*.5,1.));float3 L=normalize(float3(_Hand.xy-p,190.));float3 H=normalize(L+float3(0,0,1));float sp=pow(max(dot(n,H),0.),70.);float sf=pow(max(dot(n,H),0.),9.);
    float cr=1.-smoothstep(0.,.10,sqrt(m2)-sqrt(m1));float wd=exp(-s*s/7000.);c=DEEP*(.80+.30*sf*calm)+(RED-DEEP)*(sf*sf*.50*gR*calm+wd*.42*(.5+.5*sf));c+=(FIRE-DEEP)*sp*.55*calm;c+=CREAM*pow(sp,3.)*.50*calm*calm;c-=cr*.022*calm;c=lerp(c,_Tone[5].rgb,k*(.10+.45*wd+.25*gR*sf));
    float2 gi=floor(p/3.2);float gl=h2(gi);c+=CREAM*step(.965,gl)*pow(max(0.,sin(gl*900.+dot(_Hand.xy,float2(.035,.028))+_Clock*.6)),18.)*(.35+gR)*.8*smoothstep(.6,.95,calm);}
  else { // чёрный лак: резкий отсвет окна, под лаком тлеет цвет эффекта, знак проступает только на свету
    float sm=fbm(p*.011+float2(_Clock*.03,-_Clock*.05));float low=smoothstep(430.,20.,p.y);c=BLACK*(.62+.5*gR);c+=_Tone[2].rgb*smoothstep(.42,.85,sm)*low*(.55+.9*_Flash);
    float a=smoothstep(26.,30.,s)*smoothstep(104.,100.,s),b=smoothstep(116.,118.,s)*smoothstep(127.,125.,s);float wv=.75+.5*vn(p*.02+4.);c+=(CREAM*.115)*(a*.8+b)*wv*smoothstep(520.,120.,r);
    c+=lerp(_Tone[2].rgb*.6,_Tone[1].rgb,gR)*k*(.14+.34*exp(-r*r/21000.)+.95*(a*.8+b)*gR);
    float2 g=p/19.,i=floor(g),f=frac(g)-.5;float2 of=(h22(i)-.5)*.7;float q=h2(i+5.);float tw=pow(max(0.,sin(_Clock*(.7+q*1.6)+q*60.+dot(_Hand.xy,float2(.02,.013)))),26.);float2 e=(f-of)*19.;float st=max(0.,1.-abs(e.x)*.9)*exp(-abs(e.y)*.55)+max(0.,1.-abs(e.y)*.9)*exp(-abs(e.x)*.55);c+=lerp(_Tone[5].rgb,HOT,q)*st*tw*step(.55,q)*.9*smoothstep(.45,.9,calm);}
  // тиснёная рамка: тонкая линия, по которой бежит свет
  float ln=smoothstep(1.3,.3,abs(ed-9.));float run=pow(max(0.,1.-abs(s)/150.),2.)+pow(max(0.,sin(atan2(p.y-_High*.5,p.x-235.)*1.-_Clock*.9)),24.)*_On;
  float3 lc=_Kind==2?RED:_Kind==1?FIRE*.8:lerp(RED,CREAM,.35);c=lerp(c,lc,ln*(_Kind==2?.75:.55));c+=ln*(HOT-c)*clamp(run,0.,1.)*.95;
  // фаска по самому краю
  float bv=smoothstep(3.2,0.,ed);float2 en=ed==p.x?float2(-1,0):ed==470.-p.x?float2(1,0):ed==p.y?float2(0,-1):float2(0,1);c+=bv*(dot(en,normalize(float2(-.5,.85)))*.16+gR*.10);
  return c;}

// ---------- фигуры ----------
struct Fig{float3 c;float a,z,v,free;float3 n;};
Fig figure(float2 p,float2 off,float dt){Fig f=(Fig)0;float2 u=uvA(p+off);float4 a=G(_LayerA,u),b=G(_LayerB,u);f.a=a.a;f.z=b.b;f.free=b.a;f.n=float3(0,0,1);[branch]if(a.a>0.){f.n=nrm(a.rg);float3 P=float3(p,-b.b*150.);float lt=0.,rim=0.;
  for(int i=0;i<5;i++){if(_Lamp[i].w<=0.)continue;float3 d=float3(_Lamp[i].xyz)-P;float r=length(d);float nl=max(dot(f.n,d/r),0.);float at=_Lamp[i].w/(1.+r*r/38000.);lt=max(lt,nl*at)+min(lt,nl*at)*.25;rim+=pow(1.-f.n.z,2.5)*smoothstep(.1,.6,dot(normalize(f.n.xy+1e-4),normalize(d.xy)))*at;}
  float v=lt*(.42+.80*b.r)*(.30+.70*b.g)*lerp(1.08,.62,b.b);v+=rim*.55;v+=dt*dots(p,4.6)*.16*smoothstep(.02,.2,v);f.v=v;f.c=ramp(v);f.c=lerp(f.c,BLACK,a.b*.94*smoothstep(1.3,.4,rim));}return f;}

void put(inout float4 d,float3 c,float a){a=clamp(a,0.,1.);d=float4(d.rgb*(1.-a)+c*a,d.a*(1.-a)+a);} // цвет уже умножен на прозрачность
void Lit(inout float4 d,float3 c,float a){d.rgb+=c*a*d.a;}

// ---------- молния ----------
void bolts(inout float4 d,float2 p,float z0,float z1,inout float glow){
  float ink=0.,core=0.,hot=0.;[loop]for(int i=0;i<(int)_Segs;i++){if(_Wide[i].y<z0||_Wide[i].y>=z1)continue;float2 lo=min(_Seg[i].xy,_Seg[i].zw)-60.,hi=max(_Seg[i].xy,_Seg[i].zw)+60.;if(p.x<lo.x||p.y<lo.y||p.x>hi.x||p.y>hi.y)continue;float t;float e=seg(p,_Seg[i],t);float w=_Wide[i].x;float aa=.45;core=max(core,smoothstep(w+aa,w-aa,e));hot=max(hot,smoothstep(w*.45+aa,w*.45-aa,e));ink=max(ink,smoothstep(w+3.4+w*.25+aa,w+3.4+w*.25-aa,e)*step(1.6,w));{float sp=7.+w*2.1;glow+=max(0.,exp(-max(e-w,0.)/sp)-exp(-(58.-w)/sp))*w*.075;}}
  put(d,lerp(DEEP,FIRE,.55),ink*.92);put(d,CREAM,core);put(d,HOT,hot);}
float arcs(float2 p,float s){float q=floor(_Clock*13.);float2 w=float2(fbm(p*.035+q*3.1+s),fbm(p*.035+q*1.7+s+9.))-.5;float r=abs(vn((p+w*95.)*.030+q*5.3+s)-.5);return smoothstep(.020,.004,r)*smoothstep(.45,.72,vn(p*.02+q*2.3+s));}

#include "CardArt.hlsl"

struct Input{float4 vertex:POSITION;float4 color:COLOR;float2 at:TEXCOORD0;};
struct Output{float4 position:SV_POSITION;float4 color:COLOR;float2 at:TEXCOORD0;};
Output Vert(Input input){Output output;output.position=UnityObjectToClipPos(input.vertex);output.color=input.color;output.at=input.at;return output;}

float3 Linear(float3 c){return lerp(c/12.92,pow((max(c,0.)+.055)/1.055,2.4),step(.04045,c));}

float4 Frag(Output input):SV_Target{
    float2 p=input.at;float4 c=(float4)0;Sheet();float px=max(length(ddx(p)),length(ddy(p)));gPx=px;gLod=max(log2(px*2.),0.); // дальше производных нет: без них видеокарта и под Windows пропускает то, чего в точке не видно
    float side=_Slice.w>.5?dot(p,_Slice.xy)-_Slice.z:1e3;if(side<-px)discard; // взятую рубят пополам: каждой половине своя сторона
    float2 q=abs(p-float2(235.,_High*.5))-float2(235.,_High*.5);float sd=max(q.x,q.y);float so=length(max(q,0.));float box=smoothstep(px*.6,-px*.6,sd);
    float cut=1.,ce=1e3;
#if defined(FX_LIGHTNING)
    [loop]for(int tr=0;tr<(int)_Tears;tr++){float t;float e=seg(p,_Tear[tr],t);float w=max(0.,(abs(p.x-235.)-120.)/115.);ce=min(ce,e-7.*w*w*step(0.,w)+(w<=0.?40.:0.));}cut=smoothstep(-px*.6,px*.6,ce);
#endif
  // тень и зарево вокруг выбранной
  float2 q2=abs(p-float2(251.,_High*.5-18.))-float2(235.,_High*.5);float sh=smoothstep(px*.6,-px*.6,max(q2.x,q2.y));
  float halo=0.;[branch]if(sd>0.&&so<48.&&_On>0.){halo=exp(-so/ (15.+10.*_Flash))*(.42+.45*_Flash)*_On;halo*=(.8+.2*fbm(p*.03-_Clock*.4))*smoothstep(48.,14.,so);}
#if defined(FX_ECHO)
  for(int ec=3;ec>0;ec--){float2 o=float2(17.,16.)*float(ec)*_On;float2 q3=abs(p-float2(235.,_High*.5)-o)-float2(235.,_High*.5);float d3=max(q3.x,q3.y);float a3=(.62-.15*float(ec))*_On*(.75+.25*sin(_Clock*2.4-float(ec)*1.1));put(c,lerp(_Tone[1].rgb,_Tone[5].rgb,.35),smoothstep(px*.6,-px*.6,d3)*a3*step(0.,sd));put(c,_Tone[5].rgb,smoothstep(1.8,.8,abs(d3+1.))*a3*step(0.,sd));} // лист повторяется, как и нажатия
#endif
  put(c,lerp(_Tone[1].rgb,_Tone[5].rgb,.4),halo*step(0.,sd));put(c,_Kind==2?RED:BLACK,sh*_On*(1.-box));
  
  float3 sc=(float3)0;[branch]if(box>0.){
#if defined(FX_PLAIN)
    float K=0.; // знак тут один и крупный, внизу
#else
    float K=Sign(p,float2(300.,440.),457.,gLod+.5);
#endif
    sc=sheet(p,K);}
  Paint();float inS=box*cut;float As=lerp(.87,1.,_On);p=float2(235.,0.)+(p-float2(235.,0.))/As;

#if defined(FX_LIGHTNING)
    // за спинами: зарево разряда печатными точками, пол отражает
    float g=0.;for(int i=0;i<5;i++){float2 d=p-_Lamp[i].xy;d.y*=1.15;g+=_Lamp[i].w*exp(-dot(d,d)/9500.);}g*=.62;float dt=dots(p,6.2)*2.;float3 bg=sc;float fade=smoothstep(318.,215.,p.y);
    bg=lerp(bg,DEEP,smoothstep(.30,.62,g+dt*.34-.10)*fade*.95);bg=lerp(bg,RED,smoothstep(.62,.95,g+dt*.42-.16)*fade*.92);
    float fl=smoothstep(64.,0.,p.y);bg=lerp(bg,BLACK*.8,fl*.75);bg+=FIRE*fl*g*.42*smoothstep(.35,.9,vn(float2(p.x*.09,p.y*.012+_Clock*.8)));put(c,bg,inS);
    float gl=0.;[branch]if(p.y<430.){bolts(c,p,.55,2.,gl);Fig f=figure(p,(float2)0,1.);float fa=f.a*max(box,f.free*step(0.,p.y));put(c,f.c,fa);
    float ar=0.;[branch]if(fa>0.&&f.v*1.5>=.35)ar=arcs(p,1.)*fa;put(c,HOT,ar*(.35+.65*_Flash));gl+=ar*.25;
    bolts(c,p,-1.,.55,gl);
    gl=min(gl,1.6);Lit(c,FIRE,gl*lerp(.52,.26,fa)*inS);Lit(c,CREAM,gl*gl*lerp(.13,.06,fa)*inS);}
    // жар в разрыве листа
    float eg=exp(-max(ce,0.)/5.)*box*cut*step(120.,abs(p.x-235.));Lit(c,FIRE,eg*.9);Lit(c,CREAM,eg*eg*.7);
    put(c,FIRE*.95,(1.-c.a)*clamp(gl,0.,1.)*.8*smoothstep(56.,20.,so));
    // искры
    [branch]if(p.y<340.)for(int sk=0;sk<14;sk++){float fi=float(sk),pr=.9+h1(fi)*.7,u=frac(_Clock/pr+h1(fi+4.)),id=floor(_Clock/pr+h1(fi+4.));float4 L=_Lamp[int(h1(fi*3.+id)*3.99)];float2 v=float2(h1(fi+id*7.)-.5,h1(fi+id*3.+2.)*.8+.1)*float2(300.,240.);float2 s=L.xy+v*u-float2(0.,260.)*u*u;float2 dr=normalize(v-float2(0.,520.)*u);float2 e=p-s;float l=abs(dot(e,float2(-dr.y,dr.x))),m=abs(dot(e,dr));float k=smoothstep(1.5,.5,l)*smoothstep(8.*(1.-u)+1.,2.*(1.-u),m)*step(.2,L.w);put(c,lerp(FIRE,HOT,1.-u),k*(1.-u*u)*step(0.,s.y));}
#elif defined(FX_ICE)
    float2 u=uvA(p);float4 ic=G(_LayerC,u);float3 n=nrm(ic.rg);float th=ic.b*.9;float ca=ic.a;float3 bg=sc;
    // иней ползёт по листу вверх ото льда
    [branch]if(p.y<358.){float up=p.y-185.-40.*fbm(p*.02);float2 w=float2(fbm(p*.03),fbm(p*.03+7.))*34.;float fe=1.-abs(2.*fbm((p+w)*float2(.045,.024))-1.);fe=pow(max(fe,0.),9.);float fz=smoothstep(130.,-60.,up);bg=lerp(bg,lerp(RED,CREAM,.80),clamp(fe*fz*1.25,0.,.85));bg=lerp(bg,lerp(RED,CREAM,.42),fz*fz*.55);}
    float back=exp(-pow(length((p-float2(250.,120.))*float2(.8,1.)),2.)/21000.);bg+=(CREAM-bg)*back*(.34+.16*sin(_Clock*1.1))*(.6+.4*_On);put(c,bg,inS);
    float fa0=G(_LayerA,uvA(p)).a*box*(1.-ca);[branch]if(ca>0.||fa0>0.){
    float2 rf=n.xy*(3.+th*15.);Fig f=figure(p,-rf,.5);float cov=ca*max(box,step(p.y,92.)*step(-29.,p.x)*step(p.x,512.)+f.free*step(92.,p.y));
    put(c,lerp(f.c,lerp(DEEP,RED,.75),.72),fa0);
    // толща: сквозь лёд виден враг, глубже мутнее
    float3 V=float3(0,0,1);float fog=1.-exp(-th*3.1);float3 L1=normalize(float3(_Hand.xy-p,120.)),L2=normalize(float3(-.7,.65,.45));float wrap=.5+.5*dot(n,L2);float sun=clamp(wrap*wrap*.95+back*.42,0.,1.);
    float3 deepI=lerp(DEEP,RED,.35),midI=lerp(RED,CREAM,.50),litI=lerp(CREAM,HOT,.5);float3 body=lerp(deepI,midI,smoothstep(.10,.52,sun));body=lerp(body,litI,smoothstep(.48,.92,sun));
    float vi=f.v+.10*back;float wi=clamp(.030*gPx,.01,.05);float3 fi=lerp(lerp(DEEP,RED,.45),lerp(RED,CREAM,.30),smoothstep(.11-wi,.11+wi,vi));fi=lerp(fi,lerp(RED,CREAM,.72),smoothstep(.22-wi,.22+wi,vi));fi=lerp(fi,HOT,smoothstep(.38-wi,.38+wi,vi));fi=lerp(fi,DEEP*.6,G(_LayerA,uvA(p-rf)).b*.85);
    float3 beh=lerp(lerp(RED*.95,CREAM,.18+.42*back),fi,f.a);float3 ice=lerp(beh,lerp(beh,CREAM,.55),.20*wrap+.04);ice=lerp(ice,body,clamp(fog*1.05-.10,0.,.94));
    // трещины на двух глубинах, сдвигаются со взглядом
    for(int l=0;l<2;l++){float fl=float(l);float2 cp=p+n.xy*(13.+fl*20.)+(_Hand.xy-float2(235.,300.))*(.018+.035*fl);cp+=float2(vn(cp*.05),vn(cp*.05+5.))*16.;float sc2=lerp(46.,76.,fl);float2 g=cp/sc2,i=floor(g),fq=frac(g);float m1=9.,m2=9.;float2 id=i,id2=i;for(int y=-1;y<=1;y++)for(int x=-1;x<=1;x++){float2 gg=float2(x,y),ww=gg+h22(i+gg+fl*31.)-fq;float e=dot(ww,ww);if(e<m1){m2=m1;id2=id;m1=e;id=i+gg;}else if(e<m2){m2=e;id2=i+gg;}}float e=(sqrt(m2)-sqrt(m1))*sc2;float ex=step(.46,h2(id+id2));float br=smoothstep(.25,.7,vn(cp*.06+fl*8.));float gli=.45+.9*pow(max(0.,dot(normalize(h22(id+id2)-.5),normalize(_Hand.xy-p+1.))),6.);ice+=(HOT-ice)*smoothstep(1.7-fl*.5,.2,e)*ex*br*gli*(1.15-.35*fl)*(.45+.55*fog+_Flash*.8);ice+=(CREAM-ice)*smoothstep(15.,0.,e)*ex*br*.24*fog;ice+=(h2(id+9.)-.5)*.07*fog;}
    // пузырьки
    {float2 g=(p+n.xy*16.)/11.,i=floor(g);float2 e=(frac(g)-.5-(h22(i)-.5)*.6)*11.;float r=1.+h2(i+2.)*1.6;ice+=(CREAM-ice)*smoothstep(.9,.2,abs(length(e)-r))*step(.86,h2(i+4.))*fog*.55;}
    // поверхность: мокрая глазурь
    float fr1=pow(1.-n.z,1.7);ice=lerp(ice,HOT,clamp(fr1*1.05,0.,.95));float3 R=reflect(-V,n);float sb=smoothstep(.30,.36,R.y)*smoothstep(.86,.80,R.y)*smoothstep(-.62,-.56,R.x)*smoothstep(.22,.16,R.x);float bar=smoothstep(.07,.04,abs(R.x+.12));ice=lerp(ice,HOT,sb*(1.-bar)*lerp(.42,.70,fog));float s1=pow(max(dot(R,L1),0.),46.),s2=pow(max(dot(R,normalize(float3(.75,.35,.55))),0.),30.);ice+=HOT*(smoothstep(.35,.55,s1)*.85+s1*.35)+CREAM*s2*.38;
    float dk=smoothstep(.55,.95,ca)*smoothstep(.40,.12,n.z);ice=lerp(ice,lerp(RED,DEEP,.35),dk*.20);ice=lerp(ice,DEEP,smoothstep(.95,.55,ca)*.55);
    put(c,min(ice,(float3)1.05),cov);}
    // звёздочки блеска
    [branch]if(p.y<374.)for(int k=0;k<2;k++){float2 g=(p+float(k)*31.)/58.,i=floor(g);for(int y=-1;y<=1;y++)for(int x=-1;x<=1;x++){float2 ii=i+float2(x,y);float2 s=(ii+.5+(h22(ii+float(k)*13.)-.5)*.9)*58.-float(k)*31.;float4 t=G(_LayerC,uvA(s));if(t.a<.6||h2(ii+1.)<.42)continue;float ph=h2(ii+6.);float tw=pow(max(0.,sin(_Clock*(.8+ph)+ph*40.+dot(_Hand.xy,float2(.017,.011)))),16.);float2 e=abs(p-s);float R2=9.+13.*ph;float st=max(0.,1.-(e.x*e.y*2.2+ (e.x+e.y)*.5)/R2);st=pow(st,3.)+exp(-dot(e,e)/10.);put(c,HOT,clamp(st*tw*1.3,0.,1.));}}
    [branch]if(p.y<120.&&box>0.){float mi=fbm(p*float2(.012,.026)+float2(_Clock*.05,_Clock*.012));put(c,CREAM,smoothstep(.48,.85,mi)*smoothstep(120.,0.,p.y)*box*.55);}
#elif defined(FX_SPIKES)
    float2 u=uvA(p);float4 tc=G(_LayerC,u);float pu=_Pulse;float2 ct=p-float2(250.,70.);float g=exp(-dot(ct*float2(.62,1.),ct*float2(.62,1.))/24000.);float dt=dots(p,6.2)*2.;float3 bg=sc;
    float hz=g*(1.06+.10*sin(_Clock*1.7)+.40*exp(-pu*3.));bg=lerp(bg,RED,smoothstep(.42,.80,hz+dt*.36-.12)*smoothstep(330.,215.,p.y)*.95);bg=lerp(bg,FIRE,smoothstep(.80,1.15,hz+dt*.30-.10)*smoothstep(300.,190.,p.y)*.8);put(c,bg,inS);
    Fig f=figure(p,(float2)0,1.);float fa=f.a*max(box,f.free*step(-60.,p.x)*step(p.x,530.));float un=p.y<0.?max(tc.g,tc.a):1.;fa*=un;[branch]if(fa>0.){
    // шип: в толще почти чёрный, края и остриё просвечивают, внутри бегут струи
    float3 n=f.n;float t=tc.r,mk=tc.g,ua=tc.b;float fres=pow(1.-n.z,1.35);float heat=exp(-Sq((t*1.15-pu*2.6)/.24))*step(pu,.9);float vein=smoothstep(.60,.95,vn(float2(ua*7.+t*3.,t*9.-_Clock*1.1))+.25*sin((ua+t*2.4)*18.))*smoothstep(1.,.25,t);
    float3 th=lerp(BLACK*.85,DEEP,clamp(t*.55+fres*.5,0.,1.));th=lerp(th,FIRE,clamp(fres*(.55+.6*t)+pow(t,5.)*.85,0.,1.));th+=(FIRE-th)*clamp(vein*(.75+.6*heat),0.,1.);th=lerp(th,FIRE,pow(1.-n.z,1.1)*.55*smoothstep(.0,.35,t));th=lerp(th,FIRE,min(heat*1.15,1.));th=lerp(th,HOT,clamp(heat*heat*(.15+.75*fres+.45*vein),0.,1.));
    float3 L1=normalize(float3(_Hand.xy-p,150.)),L2=normalize(float3(-.72,.42,.42));float s1=pow(max(dot(n,normalize(L1+float3(0,0,1))),0.),44.),s2=pow(max(dot(n,normalize(L2+float3(0,0,1))),0.),36.);float tp=1.-smoothstep(.35,.80,t);th=max(th,DEEP*.55);th+=(HOT-th)*clamp(smoothstep(.44,.52,s1)*.95+smoothstep(.50,.58,s2)*.75,0.,1.)*tp;th=lerp(th,FIRE,smoothstep(.55,.90,t)*.85);th=lerp(th,HOT,smoothstep(.86,1.,t)*.8);
    // лужа
    float2 pq=float2(p.x*.020,p.y*.075);float2 gn=float2(vn(pq*2.+float2(_Clock*.25,0.))-vn(pq*2.+float2(.6,_Clock*.2)),vn(pq*2.3+float2(3.,-_Clock*.3))-vn(pq*2.3+float2(3.,.7-_Clock*.3)));float rl=vn(float2(p.x*.035+gn.x*2.4,p.y*.02+gn.y*1.2));float3 po=lerp(DEEP*.95,RED,smoothstep(.35,.62,rl));po=lerp(po,FIRE,smoothstep(.62,.80,rl)*(.5+.5*exp(-pu*3.)));float ps=smoothstep(.80,.86,vn(float2(p.x*.028+gn.x*3.,p.y*.16+gn.y*2.)));po=lerp(po,CREAM,ps*.92);
    float4 up2=G(_LayerC,uvA(float2(p.x+gn.x*14.,p.y+4.)));po=lerp(po,CREAM,smoothstep(.35,.0,up2.a)*tc.a*.35);
    float3 cc=lerp(lerp(f.c,th,smoothstep(.35,.65,mk)),po,smoothstep(.4,.6,tc.a)*(1.-smoothstep(.35,.65,mk)));put(c,cc,fa);}
    // брызги в миг удара
    [branch]if(pu<=1.&&_On>0.&&p.y<400.)for(int i=0;i<18;i++){float fi=float(i);float x0=lerp(20.,450.,h1(fi*2.3));float2 v=float2((x0-235.)*.9+(h1(fi+3.)-.5)*90.,190.+h1(fi+8.)*230.);float tt=pu*1.35;float2 s=float2(x0,70.+h1(fi+5.)*70.)+v*tt-float2(0.,330.)*tt*tt;float r=(2.2+h1(fi+1.)*4.2)*(1.-pu*.55);float2 dr=normalize(v-float2(0.,660.)*tt);float2 e=p-s;e=float2(dot(e,dr)*.52,dot(e,float2(-dr.y,dr.x)));float dd=length(e);float on=step(pu,1.)*step(-46.,s.y)*_On;put(c,lerp(DEEP,RED,.75),smoothstep(r+.6,r-.6,dd)*on);put(c,HOT,smoothstep(r*.32,r*.15,length(e-float2(-.1,.35)*r))*on);}
    Lit(c,FIRE,exp(-pu*4.)*g*.30*inS);
#elif defined(FX_PLAIN)
    // рисунка у этого эффекта ещё нет: вместо него большой знак, за ним печатное зарево
    float2 ct=p-float2(300.,140.);float g=exp(-dot(ct,ct)/21000.)*(1.05+.12*sin(_Clock*1.6)+.5*_Flash);float dt=dots(p,6.2)*2.;float3 bg=sc;float fade=smoothstep(330.,215.,p.y);
    bg=lerp(bg,DEEP,smoothstep(.30,.62,g+dt*.34-.10)*fade*.9);bg=lerp(bg,RED,smoothstep(.62,.95,g+dt*.42-.16)*fade*.9);put(c,bg,inS);
    float soft=Sign(p,float2(300.,138.),330.,5.2),k1=Sign(p,float2(300.,138.),330.,gLod+.35),k2=Sign(p+float2(-5.,6.),float2(300.,138.),330.,gLod+.35);
    Lit(c,FIRE,soft*(.55+.35*_Flash)*inS);put(c,BLACK,k2*.9*inS);
    float sw=dot(p-_Hand.xy,normalize(float2(.62,-.78)));float3 face=lerp(FIRE,CREAM,clamp(.35+.0032*(p.y-60.)+.6*exp(-sw*sw/3600.),0.,1.));put(c,face,k1*inS);
    for(int i=0;i<12;i++){float fi=float(i),pr=1.6+h1(fi)*1.8,u=frac(_Clock/pr+h1(fi+4.)),id=floor(_Clock/pr+h1(fi+4.));float2 s=float2(90.+h1(fi+id*5.)*400.,-10.+u*300.)+float2(18.*sin(u*7.+fi),0.);float2 e=p-s;float r=1.2+h1(fi+id)*1.8;put(c,lerp(HOT,FIRE,u),smoothstep(r+.6,r-.6,length(e))*(1.-u)*inS*_On);}
#else
    Art(c,p,sc,inS,box,so,px); // остальные рисунки в CardArt.hlsl
#endif
    if(_Slice.w>.5){Lit(c,HOT,exp(-max(side,0.)/3.5));c*=smoothstep(-px*.6,px*.6,side);}
    c=saturate(c);float a=max(c.a,1.1e-4);
    return float4(Linear(min(c.rgb/a,1.))*c.a,c.a)*input.color.a; // кадр смешивается в линейном цвете
}
            ENDCG
        }
    }
}
