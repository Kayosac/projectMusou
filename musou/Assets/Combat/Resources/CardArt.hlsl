// Рисунки на карточках эффектов, по одному на вариант. Подключает CardPaint.shader, все общие функции там: figure, sheet, put, Lit, G, vn, fbm.
// p точка рисунка (x −70…540, y −50…350), sc цвет листа под ней, inS внутри ли листа, box то же без разрывов. Рисуем сзади вперёд.
// Слой C у каждого свой, что в нём лежит, написано у функции. Свет (_Lamp), вспышку (_Flash) и время от удара (_Pulse) ведёт CardPaint.cs.

float Drop(float2 e, float2 way, float fat, float len){float2 q=float2(dot(e,way),dot(e,float2(-way.y,way.x)));q.x=abs(q.x)-len;return length(float2(max(q.x,0.),q.y))-fat;}
float Edge(float d){return smoothstep(.7,-.7,d);}
float3 Mix3(float3 a,float3 b,float3 c,float t){return t<.5?lerp(a,b,t*2.):lerp(b,c,t*2.-1.);}
// печатное зарево за спинами: два тона точками
float3 Haze(float3 sc,float g,float2 p,float top){float dt=dots(p,6.2)*2.,fade=smoothstep(top,top-105.,p.y);sc=lerp(sc,DEEP,smoothstep(.30,.62,g+dt*.34-.10)*fade*.94);return lerp(sc,RED,smoothstep(.62,.95,g+dt*.42-.16)*fade*.92);}
float3 Floor(float3 sc,float2 p,float g,float from){float fl=smoothstep(from,0.,p.y);sc=lerp(sc,BLACK*.8,fl*.72);return sc+FIRE*fl*g*.40*smoothstep(.35,.9,vn(float2(p.x*.09,p.y*.012+_Clock*.5)));}
// клуб: край из круглых бугров, тень серпом со стороны от света
float2 Puff(float2 e,float r,float sd,float2 light){float a=atan2(e.y,e.x),n=6.+floor(sd*3.),x=(a/6.2831853+1.)*n+sd*7.,id=floor(x),f=x-id-.5;float b=h1(fmod(id+40.-floor(sd*7.),n)+sd*91.);float R=r*(.72+.10*b+.26*sqrt(max(.25-f*f,0.)));float2 q=e-light*r*.34;float a2=atan2(q.y,q.x),x2=(a2/6.2831853+1.)*n+sd*3.,f2=frac(x2)-.5;return float2(R-length(e),r*(.66+.22*sqrt(max(.25-f2*f2,0.)))-length(q));}

#if defined(FX_FIRE)
// C: r поле пламени от ближних (внутри тела 1, выше гаснет), g то же от дальних, b далеко ли от груди, a ближние
float Tongues(float2 p,float t,float ch,float lift,float k){
  float sway=(vn(float2(p.x*.018+3.,p.y*.012-t*1.1))-.5)*34.+(vn(float2(p.x*.05,p.y*.030-t*2.3))-.5)*16.;
  float2 u=uvA(p+float2(sway*smoothstep(-20.,140.,p.y+lift),lift));float4 c=G(_LayerC,u);float f=ch<.5?c.r:c.g;
  float n=1.-abs(2.*vn(float2(p.x*.050+ch*7.,p.y*.0125-t*1.55))-1.);n=n*.62+.38*vn(float2(p.x*.11,p.y*.034-t*3.1));return f*1.30-1.02+(n-.5)*k;}
void Flame(inout float4 c,float s,float2 p,float a,float hot){if(a<=0.)return;float w=max(.045*gPx,.004);float in0=smoothstep(-w,w,s);float3 k=lerp(RED,FIRE,smoothstep(.05,.13,s));k=lerp(k,lerp(FIRE,CREAM,.70),smoothstep(.20,.30,s+hot));k=lerp(k,HOT,smoothstep(.40,.54,s+hot));put(c,k,in0*a);}
// ряд острых языков вдоль нижнего края, слитых основаниями. k 0 передний, низкий; дальше выше и реже
void Row(inout float4 c,float2 p,float t,float k,float a,float soft){if(p.y>lerp(112.,206.,k))return;float st=33.+13.*k,x=(p.x+15.*k)/st;x+=(vn(float2(p.x*.02+k*5.,p.y*.02-t*1.9))-.5)*24.*smoothstep(-10.,80.,p.y)/st;float sum=0.;
  for(int o=-2;o<=2;o++){float id=floor(x)+float(o),fr=x-id-.5-(h1(id*2.3+k)-.5)*.6;if(id*st<-46.||id*st>470.)continue;float big=h1(id*3.7+k*9.);float tall=lerp(34.+46.*big*big,70.+95.*big,min(k,1.))*(.74+.42*vn(float2(id*1.7+k*4.,t*2.8)))+10.*_Flash;float y=(p.y+18.-6.*k-7.*h1(id*1.3))/tall;float yy=clamp(y,0.,1.);float curl=.34*sin(yy*4.2-t*6.5+id*2.1)*yy*yy;float w=lerp(.80,.62,big)*pow(yy*3.4/(1.+2.4*yy),.62)*pow(1.-yy,1.25);float d=w-abs(fr+curl);if(y<0.)d=min(d,y*tall/14.);if(y>1.)d=min(d,1.-y);sum+=exp(d*15.);}
  float s=log(max(sum,1e-6))/15.;float up=smoothstep(-20.,46.,p.y);Flame(c,s,p,a,lerp(.10,-.10,up));}
void Art(inout float4 c,float2 p,float3 sc,float inS,float box,float so,float px){
  float t=floor(_Clock*18.)/18.;float2 ct=p-float2(235.,60.);float g=exp(-dot(ct*float2(.55,1.),ct*float2(.55,1.))/30000.)*(1.0+.10*sin(_Clock*7.)*sin(_Clock*3.1)+.35*_Flash);
  float3 bg=Haze(sc,g,p,352.);bg=lerp(bg,FIRE,smoothstep(1.0,1.35,g+dots(p,6.2)*.5)*.8);put(c,bg,inS);
  [branch]if(p.y<352.){
  // дым жгутами
  float sm=fbm(float2(p.x*.013,p.y*.010-_Clock*.22)+fbm(p*.02-_Clock*.1));put(c,BLACK*.7,smoothstep(.52,.70,sm)*smoothstep(150.,240.,p.y)*smoothstep(345.,270.,p.y)*inS*.5);
  Flame(c,Tongues(p,t,1.,0.,1.35),p,inS,.02);
  float soft=smoothstep(44.,8.,so);
  Flame(c,Tongues(p,t+3.7,0.,0.,1.45),p,max(inS,soft*step(-34.,p.y)),.0);
  Row(c,p,t+2.,1.,1.,soft);
  // тело: от груди ползёт раскалённая кромка, за ней уголь с тлеющими пятнами
  Fig f=figure(p,(float2)0,1.);float fa=f.a*max(box,f.free)*smoothstep(-36.,-10.,p.y);float far=G(_LayerC,uvA(p)).b+(vn(p*.055)-.5)*.30+(vn(p*.16)-.5)*.10;float bf=lerp(.10,1.05,smoothstep(0.,2.6,_Pulse));
  float burnt=smoothstep(.0,.03,bf-far),lip=exp(-abs(bf-far)/.028);float cr=abs(vn(p*.085+7.)-.5)+abs(vn(p*.21)-.5)*.35;float ember=smoothstep(.115,.02,cr)*(.45+.55*sin(_Clock*2.6+vn(p*.03)*14.));
  float rl=pow(1.-f.n.z,1.5)*(.55+.45*vn(p*.05-_Clock));float3 coal=lerp(BLACK*.75,DEEP*.72,smoothstep(.28,.36,f.v));coal=lerp(coal,lerp(DEEP,RED,.55),smoothstep(.50,.60,f.v));coal=lerp(coal,FIRE,smoothstep(.80,.90,f.v)*.9);coal=lerp(coal,FIRE,smoothstep(.34,.52,rl));coal=lerp(coal,CREAM,smoothstep(.62,.85,rl)*.8);coal=lerp(coal,BLACK*.6,G(_LayerA,uvA(p)).b*.6);coal+=(FIRE-coal)*clamp(ember,0.,1.)*smoothstep(.05,.45,bf-far)*.9;coal=lerp(coal,CREAM,clamp(ember-.55,0.,1.)*.9);
  float3 b=lerp(f.c,coal,burnt);b=lerp(b,HOT,clamp(lip*1.2,0.,1.)*step(_Pulse,4.));put(c,b,fa);
  // языки с плеч и спины поверх тела
  float s1=Tongues(p,t+9.1,0.,46.,1.9)-.50;Flame(c,s1,p,max(inS,soft*step(-34.,p.y)),.0);
  // стена огня по нижнему краю, лезет за лист
  Row(c,p,t,0.,1.,soft);
  // искры
  for(int i=0;i<18;i++){float fi=float(i),pr=1.3+h1(fi)*1.5,u=frac(_Clock/pr+h1(fi+4.)),id=floor(_Clock/pr+h1(fi+4.));float2 s=float2(-40.+h1(fi+id*5.)*550.,-10.+u*(260.+90.*h1(fi+9.)));s.x+=26.*sin(u*6.+fi)+u*30.;float2 w=normalize(float2(26.*6.*cos(u*6.+fi)+30.,300.));float d=Drop(p-s,w,1.5+h1(fi+id)*1.6*(1.-u),2.5);put(c,lerp(HOT,FIRE,u*u),Edge(d)*(1.-u*u*u)*max(inS,soft)*(.4+.6*_On));}
  }
  Lit(c,FIRE,(g*.12+.20*_Flash)*inS);
}
#elif defined(FX_BOMB)
// C нет. Середина взрыва там, где разрывает дальнего
float Star(float2 e,float n,float r0,float r1,float sd,float turn){float a=atan2(e.y,e.x)+turn,x=(a/6.2831853+1.)*n,id=floor(x),f=abs(x-id-.5)*2.;float L=lerp(.52,1.,h1(fmod(id,n)*7.3+sd));return lerp(r0,r1*L,pow(1.-f,1.55))-length(e);}
void Art(inout float4 c,float2 p,float3 sc,float inS,float box,float so,float px){
  float2 C=float2(239.,170.),e=p-C;float r=length(e),pu=_Pulse,gr=1.-exp(-pu*7.),S=lerp(.62,1.,gr)+.018*min(pu,3.),out0=smoothstep(47.,30.,so);float jig=.03*sin(floor(_Clock*14.)*2.4);float pc=lerp(.35,min(pu,3.4),step(pu,8.)),low=lerp(.70,1.,_On),roof=lerp(275.,345.,_On); // roof: выше уже цифры
  float g=exp(-r*r/34000.)*(1.15+.5*_Flash);float3 bg=Haze(sc,g*1.05,p,356.);
  // лучи света по листу
  float ra=atan2(e.y,e.x);float ry=smoothstep(.35,.75,vn(float2(ra*7.+9.,_Clock*.25)))*smoothstep(30.,130.,r)*exp(-r/210.);bg+=(FIRE-bg)*ry*.42*smoothstep(352.,240.,p.y);put(c,bg,inS);
  float3 k0=(float3)0;float fa=0.,core=0.;float2 pf=p;
  [branch]if(p.y<396.){
  float s2=Star(e/S/low,17.,58.,232.,3.,jig),s1=Star(e/S/low,15.,46.,205.,11.,-jig+.2),s0=Star(e/S,11.,30.,118.,5.,jig*2.+.4);
  put(c,DEEP,smoothstep(-.8,.8,s2)*max(inS,out0*smoothstep(-4.,14.,p.y))*smoothstep(352.,300.,p.y));
  // клубы
  for(int i=0;i<13;i++){float fi=float(i),a=fi*2.39996+.4,d=(96.+62.*h1(fi+2.))*S*(1.+.05*pc)*low,R=(25.+21.*h1(fi+8.))*(.7+.3*gr)*(1.+.05*pc)*low;float2 at=float2(cos(a),sin(a)*.86)*d;if(dot(e-at,e-at)>Sq(R+5.))continue;float2 q=Puff(e-at,R,h1(fi+20.),normalize(-at));float in0=smoothstep(-.8,.8,q.x);float3 k=lerp(lerp(DEEP,RED,.55),lerp(RED,CREAM,.45),smoothstep(-1.,1.,q.y));float hot=smoothstep(.0,.5,(R*.5-length(e-at*.80))/R+.25*_Flash);k=lerp(k,lerp(FIRE,HOT,.5),hot);put(c,BLACK*.8,smoothstep(-3.6,-2.,q.x)*max(inS,out0)*.8);put(c,k,in0*max(inS,out0));}
  put(c,RED,smoothstep(-.8,.8,s1+9.)*max(inS,out0));put(c,FIRE,smoothstep(-.8,.8,s1)*max(inS,out0));put(c,CREAM,smoothstep(-.8,.8,s0+20.)*inS);put(c,HOT,smoothstep(-.8,.8,s0)*inS);
  // кого рвёт: чёрный на белом, остальных разбрасывает от середины
  pf=C+e/lerp(.90,1.,gr)*(1.-.012*min(pu,3.));Fig f=figure(pf,(float2)0,1.);core=step(.62,f.z)*step(length(pf-float2(239.,150.)),128.);fa=f.a*max(box,f.free*step(-46.,p.y)*step(so,54.));
  k0=f.c;float eg=pow(1.-f.n.z,1.6);k0=lerp(k0,HOT,smoothstep(.35,.9,eg*max(dot(normalize(f.n.xy+1e-4),normalize(-e)),0.))*.9);k0=lerp(k0,lerp(BLACK,DEEP,.25)+FIRE*eg*.9,core);
  put(c,k0,fa*(1.-core));
  // осколки и капли летят наружу
  for(int j=0;j<26;j++){float fi=float(j),a=fi*2.39996+h1(fi),v=150.+210.*h1(fi+5.),tt=1.-exp(-pu*(2.2+h1(fi+7.)));float2 w=float2(cos(a),sin(a));float2 s=w*(40.+v*tt)-float2(0.,26.*pu*pu*.5);float big=h1(fi+11.);float d=Drop(e-s,normalize(w-float2(0.,.12*pu)),(1.6+3.4*big)*(1.-.18*pu),(6.+16.*big)*exp(-pu*1.2)+1.);float al=max(inS,out0)*step(pu,3.4)*smoothstep(roof,roof-30.,p.y);put(c,big>.45?BLACK:lerp(FIRE,HOT,big),Edge(d)*al);}
  }
  float gl=exp(-r/ (70.+40.*_Flash));Lit(c,FIRE,gl*(.55+.5*_Flash)*inS);Lit(c,HOT,exp(-r*r/2600.)*.35*inS+_Flash*_Flash*.35*inS);
  [branch]if(fa*core>0.){float2 ch=pf-float2(239.,186.);float cg=exp(-dot(ch,ch)/520.)*(1.05+.25*sin(_Clock*9.)),cv=abs(vn(pf*.10+3.)-.5)+abs(vn(pf*.26)-.5)*.4;k0=lerp(k0,FIRE,smoothstep(.16,.02,cv)*exp(-length(ch)/46.)*1.4);k0=lerp(k0,FIRE,smoothstep(.35,.60,cg));k0=lerp(k0,HOT,smoothstep(.62,.95,cg));put(c,k0,fa*core);}
}
#elif defined(FX_MINES)
// C: r волдырь (макушка 1), g близко ли к заряду в груди, b чей труп (1 ближний, 0,66 левый, 0,33 правый), a трупы
float Beat(float t){float b=0.;float at[5]={.25,.95,1.5,1.92,2.22};for(int i=0;i<5;i++)b=max(b,exp(-Sq((t-at[i])/.13)));return b;}
void Burst(inout float4 c,float2 p,float2 at,float R,float t,float sd,float a){
  if(t<0.||t>1.5)return;float2 e=p-at;e.y*=1.05;float ln=length(e);if(ln>R*2.2)return;float gr=1.-exp(-t*13.),an=atan2(e.y,e.x);
  for(int i=0;i<8;i++){float fi=float(i),q=fi*.82+sd,d=R*(.40+.32*h1(fi+sd))*(gr+.25*t),r=R*(.24+.16*h1(fi+sd+4.))*(.6+.4*gr)*(1.-smoothstep(.75,1.5,t));float2 o=float2(cos(q),abs(sin(q))*.95+.1+t*.25)*d;float2 u=Puff(e-o,r,h1(fi+sd+9.),float2(-.4,.8));put(c,BLACK*.8,smoothstep(-3.2,-1.8,u.x)*a*.8);float3 k=lerp(lerp(RED,DEEP,.25),lerp(RED,CREAM,.62),smoothstep(-1.,1.,u.y));k=lerp(k,lerp(FIRE,HOT,.45),smoothstep(.3,-.2,(length(e-o*.6)-r*.5)/r)*exp(-t*2.));put(c,k,smoothstep(-.8,.8,u.x)*a);}
  float fade=1.-smoothstep(.16,.42,t);float x=(an/6.2831853+1.)*13.+sd,id=floor(x),f=1.-abs(frac(x)-.5)*2.;float L=lerp(.45,1.,h1(fmod(id,13.)+sd*3.));float s=(R*.22+R*1.15*L*pow(f,1.8))*gr*fade-ln;put(c,FIRE,smoothstep(-.8,.8,s)*a*step(.02,fade));put(c,HOT,smoothstep(-.8,.8,s-R*.26*fade)*a*step(.02,fade));}
void Art(inout float4 c,float2 p,float3 sc,float inS,float box,float so,float px){
  float pu=_Pulse,b=Beat(pu),live=step(pu,8.);b=lerp(.55,b,live);float boom=smoothstep(2.45,2.5,pu)*live;float t1=pu-2.5,t2=pu-2.82;
  float hz=0.;hz+=exp(-dot((p-float2(130.,110.))*float2(.8,1.2),(p-float2(130.,110.))*float2(.8,1.2))/9000.)*(.35*b+1.5*exp(-max(t1,0.)*3.)*step(0.,t1));hz+=exp(-dot((p-float2(390.,140.))*float2(.8,1.2),(p-float2(390.,140.))*float2(.8,1.2))/9000.)*(.35*b+1.5*exp(-max(t2,0.)*3.)*step(0.,t2));hz+=exp(-dot((p-float2(175.,40.))*float2(.55,1.1),(p-float2(175.,40.))*float2(.55,1.1))/12000.)*(.55+.45*b);
  float3 bg=Haze(sc,hz*.85+.18,p,345.);float gy=smoothstep(158.,120.,p.y);bg=lerp(bg,BLACK*.85,gy*.75);
  // земля: свет от зарядов лужами
  float2 a1=(p-float2(180.,28.))*float2(.0062,.018),a2=(p-float2(130.,82.))*float2(.0085,.026),a3=(p-float2(400.,112.))*float2(.0080,.028);float pool=exp(-dot(a1,a1))*(.55+.6*b)+(exp(-dot(a2,a2))+exp(-dot(a3,a3)))*(.35+.5*b);float dg=dots(p*float2(.8,1.6),5.)*2.;bg=lerp(bg,DEEP,smoothstep(.30,.55,pool+dg*.25-.08)*gy);bg=lerp(bg,RED,smoothstep(.60,.90,pool+dg*.3-.10)*gy);bg=lerp(bg,FIRE,smoothstep(1.0,1.35,pool+dg*.3-.1)*gy);put(c,bg,inS);float4 q=G(_LayerC,uvA(p));float corpse=smoothstep(.4,.6,q.a);
  [branch]if(p.y<352.){
  Fig f=figure(p,(float2)0,1.);float fa=f.a*max(box,f.free*step(-48.,p.y));
  // живые за ними подсвечены снизу
  float3 k=f.c;float up=smoothstep(.1,.8,-f.n.y)*smoothstep(260.,90.,p.y);k=lerp(k,FIRE,up*(.35+.55*b));put(c,k,fa*(1.-smoothstep(.0,.1,q.a)));
  float s0=max(inS,smoothstep(50.,26.,so));Burst(c,p,float2(128.,104.),118.,t1,1.7,s0);Burst(c,p,float2(392.,140.),112.,t2,5.1,s0);
  // тело раскаляется изнутри, волдыри просвечивают
  float mine=q.b>.83?1.:q.b>.5?1.-step(0.,t1)*step(t1,1.3)*live:1.-step(0.,t2)*step(t2,1.3)*live;float h=q.g*(.55+.75*b);float core=h*smoothstep(-.2,.9,f.n.z);float3 m=f.c*lerp(1.,.55,q.g);m=lerp(m,DEEP,.45*q.g);m=lerp(m,RED,smoothstep(.30,.62,core));m=lerp(m,FIRE,smoothstep(.55,.92,core));m=lerp(m,CREAM,smoothstep(.95,1.25,core));
  float dome=q.r,ve=smoothstep(.06,.0,abs(vn(p*.085+3.)-.5))*(1.-dome*.6);float3 bl=lerp(lerp(DEEP,RED,.5),FIRE,smoothstep(.10,.55,dome*(.65+.5*b)));bl=lerp(bl,CREAM,smoothstep(.55,.95,dome*(.60+.55*b)));bl=lerp(bl,HOT,smoothstep(.85,1.2,dome*(.55+.75*b)));bl=lerp(bl,DEEP,ve*.75);m=lerp(m,bl,smoothstep(.02,.16,dome));float3 H=normalize(normalize(float3(_Hand.xy-p,150.))+float3(0,0,1));m+=(HOT-m)*smoothstep(.45,.55,pow(max(dot(f.n,H),0.),40.))*smoothstep(.05,.3,dome)*.9;
  m=lerp(m,BLACK,G(_LayerA,uvA(p)).b*.85*(1.-smoothstep(.3,.8,core)*.6));put(c,m,fa*corpse*mine);
  // под конец сквозь шкуру бьют лучи
  float2 e=p-float2(172.,52.);float an=atan2(e.y,e.x);float ry=pow(max(vn(float2(an*6.+2.,floor(_Clock*14.)*1.7))-.45,0.)*1.9,2.)*exp(-length(e)/80.)*(.25+.75*b);put(c,lerp(FIRE,HOT,.6),clamp(ry*1.6*smoothstep(12.,40.,length(e)),0.,.92)*s0*step(-.35,e.y/ (length(e)+1.)));
  for(int i=0;i<16;i++){float fi=float(i),pr=.8+h1(fi)*.9,u=frac(_Clock/pr+h1(fi+4.)),id=floor(_Clock/pr+h1(fi+4.));float sl=h1(fi*3.+id);float2 o=sl<.5?float2(172.,58.):sl<.75?float2(130.,104.):float2(392.,140.);float2 v=float2(h1(fi+id*7.)-.5,.35+h1(fi+id*3.)*.8)*float2(170.,190.);float2 s=o+v*u-float2(0.,120.)*u*u;put(c,lerp(HOT,FIRE,u),Edge(Drop(p-s,normalize(v-float2(0.,240.)*u),1.1+1.1*h1(fi+id),3.*(1.-u)))*(1.-u*u)*s0*(.35+.65*b));}}
  Lit(c,FIRE,(q.g*b*.25*corpse+boom*exp(-max(t1,0.)*5.)*.35)*inS);Lit(c,HOT,(exp(-max(t1,0.)*16.)*step(0.,t1)+exp(-max(t2,0.)*16.)*step(0.,t2))*.35*inS*live);
}
#elif defined(FX_VORTEX)
// C нет. Воронка настоящий раструб: для каждой точки ищем, где взгляд в него входит и где выходит. Та же форма, что в бою (GunFunnel)
#define THROAT float2(235.,26.)
#define TALL 318.
float Bell(float h){return 9.+228.*pow(clamp(h/TALL,0.,1.),2.7);}
float4 Wall(float2 p,float side,out float veil){float2 q=p-THROAT;veil=0.;if(abs(q.x)>Bell(q.y+52.)+4.)return (float4)0;float h=q.y,r=0.,far=0.;for(int k=0;k<6;k++){r=Bell(h);far=sqrt(max(r*r-q.x*q.x,0.));h=q.y+side*far*.20;}
  float up=h/TALL,there=smoothstep(0.,.05*r+1.2,r-abs(q.x))*step(0.,up)*step(up,1.);float turn=atan2(side*far,q.x)/6.2831853;float s=frac(3.*turn+3.4*log(max(up,0.)+.42)-_Clock*.62);float rim=1.-far/max(r,1.);
  float arm=clamp(pow(s,1.7)*smoothstep(0.,.10,1.-s)*1.3,0.,1.);float fine=vn(float2(turn*38.+up*22.-_Clock*5.,up*9.));arm*=.72+.42*fine;float stem=pow(max(1.-rim,0.),.7)*.8;arm=lerp(stem,arm,smoothstep(.10,.34,up));float fade=there*smoothstep(1.,.80,up);veil=fade*(.30+.70*rim*rim);return float4(arm*fade,smoothstep(.70,.05,up)*arm*fade,up,rim);}
void Art(inout float4 c,float2 p,float3 sc,float inS,float box,float so,float px){
  float2 q=p-THROAT;float g=exp(-q.x*q.x/9000.)*smoothstep(330.,20.,p.y)*.75+exp(-dot(q*float2(.45,1.5),q*float2(.45,1.5))/7000.)*(1.+.4*_Flash);float2 sw=p-float2(235.,300.);
  float an=atan2(sw.y*2.6,sw.x),rr=length(sw*float2(1.,2.6));float spir=smoothstep(.62,.95,vn(float2(an*2.2+rr*.018+_Clock*1.3,rr*.012)))*smoothstep(420.,120.,rr);float3 bg=Haze(sc,g,p,356.);bg+=(RED-bg)*spir*.22*inS;
  float gy=smoothstep(92.,56.,p.y);bg=lerp(bg,BLACK*.8,gy*.55);float2 pl=q*float2(.0060,.021);float po=exp(-dot(pl,pl))*(1.+.3*_Flash),dg=dots(p*float2(.8,1.7),5.)*2.;bg=lerp(bg,DEEP,smoothstep(.28,.5,po+dg*.25-.08)*gy);bg=lerp(bg,RED,smoothstep(.52,.80,po+dg*.3-.1)*gy);bg=lerp(bg,FIRE,smoothstep(.85,1.1,po+dg*.25-.1)*gy);put(c,bg,inS);
  [branch]if(p.y<352.){
  float s0=max(inS,smoothstep(54.,28.,so)*step(-20.,p.y));float vb,vf;float4 wb=Wall(p,-1.,vb),wf=Wall(p,1.,vf);
  float2 sh=float2(sin(_Clock*1.9)*3.,cos(_Clock*1.5)*2.)*_On;Fig f=figure(p,sh*smoothstep(90.,220.,p.y),1.);float fa=f.a*max(box,f.free*step(-40.,p.y));float nearer=smoothstep(.40,.34,f.z);
  // край тел, обращённый к воронке, горит
  float2 to=normalize(float2(235.,clamp(p.y,40.,300.))-p+1e-3);float eg=pow(1.-f.n.z,1.5)*smoothstep(.1,.7,dot(normalize(f.n.xy+1e-4),to));float3 k=lerp(f.c,lerp(FIRE,CREAM,.4),clamp(eg*1.15,0.,1.)*.85);
  put(c,lerp(k,DEEP,.35),fa*(1.-nearer));
  put(c,lerp(BLACK,DEEP,.55),clamp(vb*1.5,0.,.92)*s0);put(c,lerp(RED,FIRE,wb.y),clamp(wb.x*.75,0.,1.)*s0);
  put(c,lerp(DEEP,RED,.30),clamp(vf*.75,0.,.8)*s0);float3 a=lerp(FIRE,CREAM,smoothstep(.10,.70,wf.x*.7+wf.y*.6));a=lerp(a,HOT,smoothstep(.45,.95,wf.y));put(c,a,clamp(wf.x*lerp(.95,1.3,wf.y),0.,1.)*s0);Lit(c,FIRE,(wf.x*.30+vf*.12+vf*wf.w*wf.w*.35)*s0);
  // горло: раскалённая точка у пола
  float2 th=q*float2(.55,1.25)+float2(0.,2.);put(c,HOT,exp(-dot(th,th)/90.)*inS);Lit(c,FIRE,exp(-length(th)/34.)*.8*inS);
  put(c,k,fa*nearer);
  // пыль: половина слетается по земле, половина закручивается по стенкам
  for(int i=0;i<30;i++){float fi=float(i),pr=1.1+h1(fi)*1.3,u=frac(_Clock/pr+h1(fi+4.)),id=floor(_Clock/pr+h1(fi+4.));float2 s,w;if(i<13){float a0=h1(fi+id*3.)*6.2831853,d=(1.-u*u)*(150.+130.*h1(fi+id));float a1=a0+u*1.6;s=THROAT+float2(cos(a1)*d,sin(a1)*d*.26+3.);float a2=a1+.05,d2=(1.-(u+.03)*(u+.03))*(150.+130.*h1(fi+id));w=THROAT+float2(cos(a2)*d2,sin(a2)*d2*.26+3.)-s;}
    else{float h=TALL*(.06+.86*u),a1=h1(fi+id)*6.28+u*11.+_Clock*.3;s=THROAT+float2(cos(a1)*Bell(h)*1.04,h-sin(a1)*Bell(h)*.20);float h2_=h+6.,a2=a1+.16;w=THROAT+float2(cos(a2)*Bell(h2_)*1.04,h2_-sin(a2)*Bell(h2_)*.20)-s;if(sin(a1)<-.15&&wf.x>.3)continue;}
    float r=1.1+1.5*h1(fi+id*2.);float d=Drop(p-s,normalize(w+1e-4),r,4.+5.*h1(fi));put(c,h1(fi+7.)<.45?FIRE:CREAM,Edge(d)*smoothstep(0.,.12,u)*smoothstep(1.,.85,u)*s0*smoothstep(345.,310.,p.y));}}
}
#elif defined(FX_RIOT)
// C: r нарост, g мятежник, b близко ли к наросту, a нарост
void Art(inout float4 c,float2 p,float3 sc,float inS,float box,float so,float px){
  float pu=_Pulse,bt=frac(_Clock*.85),hb=exp(-bt*5.)+.6*exp(-Sq((bt-.22)/.06));hb=lerp(.45,hb,_On);float2 ct=p-float2(235.,120.);float g=exp(-dot(ct*float2(.62,1.),ct*float2(.62,1.))/26000.)*(.92+.14*hb+.4*_Flash);
  float3 bg=Haze(sc,g,p,352.);
  // зов: кольца от главного
  float2 e=(p-float2(115.,190.))*float2(1.,1.12);float r=length(e);[branch]if(p.y<350.)for(int i=0;i<3;i++){float u=frac(_Clock*.42+float(i)/3.),R=26.+u*330.;float w=(5.5*(1.-u)+1.2);float ar=smoothstep(.12,.5,vn(float2(atan2(e.y,e.x)*3.+float(i)*7.,2.)));bg=lerp(bg,FIRE,Edge(abs(r-R)-w)*(1.-u)*(1.-u)*ar*.85*smoothstep(350.,290.,p.y)*lerp(.35,1.,_On));}
  bg=Floor(bg,p,g,64.);put(c,bg,inS);
  [branch]if(p.y<352.){
  Fig f=figure(p,(float2)0,1.);float4 q=G(_LayerC,uvA(p));float fa=f.a*max(box,f.free*step(-48.,p.y));float reb=smoothstep(.4,.6,q.g),gr=smoothstep(.4,.6,q.r);
  // чужие: тёмные, серые, только край зелёный
  float gy=dot(f.c,float3(.30,.55,.15));float3 k=lerp(f.c,(float3)gy*lerp(float3(1.,1.,1.),CREAM,.5),.55)*.78;k=lerp(BLACK*.9,k,.82);
  // мятежник: зелёный насквозь, край горит, от наростов под кожей расходится свет
  float fr=pow(1.-f.n.z,1.5);float3 mm=lerp(BLACK,DEEP,smoothstep(.10,.30,f.v));mm=lerp(mm,RED,smoothstep(.34,.50,f.v));mm=lerp(mm,FIRE,smoothstep(.62,.80,f.v)*.85);mm=lerp(mm,CREAM,smoothstep(1.0,1.25,f.v));float ve=smoothstep(.075,.0,abs(vn(p*.060+f.n.xy*1.5)-.5)+.03)*smoothstep(.25,.9,q.b);mm=lerp(mm,FIRE,clamp(ve*(.6+.7*hb),0.,1.));mm+=(FIRE-mm)*q.b*q.b*(.16+.34*hb);mm=lerp(mm,lerp(FIRE,CREAM,.35),smoothstep(.30,.75,fr));mm=lerp(mm,BLACK,G(_LayerA,uvA(p)).b*.8);
  // нарост: полупрозрачный пузырь, внутри тлеет ядро
  float nz=f.n.z;float3 b=lerp(DEEP,RED,smoothstep(.15,.6,nz));b=lerp(b,FIRE,smoothstep(.45,.92,nz)*(.65+.45*hb));b=lerp(b,CREAM,smoothstep(.80,1.02,nz)*(.35+.65*hb));b=lerp(b,FIRE,smoothstep(.55,.15,nz)*.75);float3 H=normalize(normalize(float3(_Hand.xy-p,160.))+float3(0,0,1)),H2=normalize(float3(-.5,.62,1.5));b=lerp(b,HOT,smoothstep(.42,.52,pow(max(dot(f.n,H),0.),36.)));b=lerp(b,HOT,smoothstep(.46,.56,pow(max(dot(f.n,H2),0.),60.)));b=lerp(b,BLACK,G(_LayerA,uvA(p)).b*.75);
  float3 z=lerp(lerp(k,mm,reb),b,gr);put(c,z,fa);Lit(c,FIRE,(gr*(.10+.35*hb)+q.b*reb*.08*hb)*fa);
  // свечение вокруг наростов и искры, которые уходят вверх
  float gl=G(_LayerC,uvA(p)).r;float2 o=float2(9.,0.);gl=0.;for(int j=0;j<8;j++){float a=float(j)*.7854;gl+=tex2Dlod(_LayerC,float4(clamp(uvA(p+float2(cos(a),sin(a))*13.),0.,1.)*float2(1.,-1.)+float2(0.,1.),0.,gLod+3.)).r;}gl*=.125;Lit(c,FIRE,gl*(1.-gr)*(.35+.65*hb)*inS);put(c,FIRE,gl*(1.-c.a)*.8*(.4+.6*hb));
  for(int m=0;m<18;m++){float fi=float(m),pr=1.5+h1(fi)*1.4,u=frac(_Clock/pr+h1(fi+4.)),id=floor(_Clock/pr+h1(fi+4.));float w=h1(fi*3.+id);float2 s=(w<.4?float2(52.,196.):w<.6?float2(130.,150.):w<.8?float2(440.,166.):float2(390.,100.))+float2((h1(fi+id)-.5)*56.,-10.+u*150.);s.x+=14.*sin(u*7.+fi);float d=length(p-s)-(2.6*(1.-u)+.7);put(c,lerp(HOT,FIRE,u),Edge(d)*(1.-u*u)*max(inS,smoothstep(46.,20.,so)));}}
  Lit(c,FIRE,_Flash*.20*inS);
}
#elif defined(FX_BALL)||defined(FX_VOLLEY)
// C: r какое ядро (у залпа пять тонов по 0,2), a ядро
// хвост кометы: a где начался, b где тело. x сама лента, y насколько к середине, z нитки по бокам, w доля пути
float4 Tail(float2 p,float2 a,float2 b,float w0,float w1,float bend,float sd){float2 d=b-a;float L=length(d);d/=L;float2 n=float2(-d.y,d.x),q=float2(dot(p-a,d),dot(p-a,n));float u=q.x/L;if(u<-.03||q.x>L+w1||abs(q.y)>w1*2.4+abs(bend)+8.)return float4(0.,0.,0.,u);q.y-=bend*saturate(u)*(1.-saturate(u))*4.+(vn(float2(q.x*.022-_Clock*7.,sd))-.5)*7.*(1.-saturate(u));float uc=clamp(u,0.,1.);float w=lerp(w0,w1,pow(uc,1.6));if(u>1.)w=w1*sqrt(max(1.-Sq((q.x-L)/w1),0.));w*=.90+.16*vn(float2(q.x*.05-_Clock*13.,sd+3.));float e=w-abs(q.y);if(q.x>L+w1)e=-9.;float on=smoothstep(-.02,.06,u);float th=0.;for(int i=0;i<2;i++){float s=i==0?1.:-1.;float o=s*w*(1.55+.28*sin(u*5.+_Clock*2.+s));th=max(th,Edge(abs(q.y-o)-lerp(.5,2.1,uc)*step(u,1.))*smoothstep(.10,.45,u)*smoothstep(.80,.62,u));}return float4(smoothstep(-.8,.8,e)*on,clamp(e/max(w,1.),0.,1.),th,u);}
void Ribbon(inout float4 c,float4 t,float a,float dim,float under){float3 k=lerp(lerp(RED,FIRE,.35),FIRE,smoothstep(.03,.20,t.y));k=lerp(k,CREAM,smoothstep(.20,.42,t.y));k=lerp(k,HOT,smoothstep(.46,.75,t.y));float sr=vn(float2(t.w*9.-_Clock*6.,t.y*7.+sign(t.z)));k=lerp(k,lerp(RED,FIRE,.7),smoothstep(.50,.72,sr)*.55*smoothstep(.1,.5,t.w)*(1.-smoothstep(.75,1.,t.y)*.6));k=lerp(k,lerp(RED,FIRE,.35+.65*smoothstep(.95,.35,t.y)),under*smoothstep(.45,.85,t.w));put(c,lerp(k,RED,dim),t.x*a*smoothstep(-.02,.28,t.w));put(c,CREAM,t.z*a*.85);}
float3 HotBody(Fig f,float2 p,float ink){float v=f.v*(.46+.40*f.n.z);float3 k=lerp(lerp(DEEP,RED,.75),lerp(RED,FIRE,.6),smoothstep(.12,.22,v));k=lerp(k,FIRE,smoothstep(.28,.38,v));k=lerp(k,CREAM,smoothstep(.46,.56,v));k=lerp(k,HOT,smoothstep(.70,.85,v));k=lerp(k,HOT,smoothstep(.55,.95,pow(1.-f.n.z,1.6))*.8);return lerp(k,lerp(BLACK,DEEP,.6),ink*.92);}
// чёрный обвод ядра: без него белое тело тонет в белом хвосте
float Rim(float2 p,float w){float m=0.;for(int i=0;i<8;i++){float a=float(i)*.7853982;m=max(m,G(_LayerC,uvA(p+float2(cos(a),sin(a))*w)).a);}return smoothstep(.35,.65,m);}
void Others(inout float4 c,Fig f,float2 p,float a){float3 k=f.c*.92;put(c,k,a);}
void Shards(inout float4 c,float2 p,float2 at,float2 way,float a,float sd){for(int i=0;i<12;i++){float fi=float(i)+sd*17.,pr=.55+h1(fi)*.6,u=frac(_Clock/pr+h1(fi+4.)),id=floor(_Clock/pr+h1(fi+4.));float an=(h1(fi+id*3.)-.5)*3.4;float2 w=float2(way.x*cos(an)-way.y*sin(an),way.x*sin(an)+way.y*cos(an));float2 s=at+w*(18.+u*(70.+70.*h1(fi+id)))-float2(0.,46.*u*u);put(c,h1(fi+9.)<.5?HOT:FIRE,Edge(Drop(p-s,normalize(w-float2(0.,.8*u)),1.+1.4*h1(fi+id),7.*(1.-u)))*(1.-u*u)*a*(.3+.7*_On));}}
void Art(inout float4 c,float2 p,float3 sc,float inS,float box,float so,float px){
  float s0=max(inS,smoothstep(56.,34.,so)*step(-46.,p.y));float2 sh=float2(sin(floor(_Clock*20.)*1.7),cos(floor(_Clock*20.)*2.3))*1.1*_On;
#if defined(FX_BALL)
  float2 A=float2(-95.,54.),B=float2(452.,128.);float2 d=normalize(B-A);float al=dot(p-A,d)/length(B-A),ac=dot(p-A,float2(-d.y,d.x));float g=exp(-ac*ac/(5200.+9000.*clamp(al,0.,1.)))*(.55+.55*smoothstep(-.1,.9,al))*(1.+.35*_Flash);
  // полосы скорости по листу
  float st=smoothstep(.66,.9,vn(float2(al*3.2-_Clock*3.4,ac*.075)))*smoothstep(190.,60.,abs(ac));float3 bg=Haze(sc,g,p,350.);bg=lerp(bg,lerp(RED,CREAM,.35),st*.5*smoothstep(345.,260.,p.y)*lerp(.4,1.,_On));bg=Floor(bg,p,g*.6,48.);put(c,bg,inS);
  [branch]if(p.y<352.){
  Fig f=figure(p,(float2)0,1.);float4 q=G(_LayerC,uvA(p));float me=smoothstep(.4,.6,q.r);float fa=f.a*max(box,f.free*step(-40.,p.y));Others(c,f,p,fa*(1.-smoothstep(.0,.1,q.a)));
  float4 t=Tail(p,A,B+float2(14.,4.),5.,40.,-10.,1.);Ribbon(c,t,s0,0.,1.);Lit(c,FIRE,g*g*.16*inS+t.x*.06*inS);put(c,lerp(BLACK,DEEP,.35),Rim(p+sh,2.6)*max(box,step(-40.,p.y))*.92);
  Fig fb=figure(p,sh,1.);float4 q2=G(_LayerC,uvA(p+sh));float ma=fb.a*smoothstep(.4,.6,q2.r)*max(box,1.);put(c,HotBody(fb,p,G(_LayerA,uvA(p+sh)).b),ma);
  // ударная волна перед головой
  float2 e=p-float2(512.,122.);float an=dot(normalize(e),d);for(int i=0;i<2;i++){float R=54.+float(i)*17.+5.*sin(_Clock*17.+float(i)*2.);float w=Edge(abs(length(e*float2(1.,.88))-R)-(2.3-float(i))*smoothstep(.15,.9,an))*smoothstep(.15,.5,an);put(c,i==0?HOT:CREAM,w*s0*.9);}
  Shards(c,p,float2(500.,126.),-d,s0,1.);}
#else
  float2 O=float2(240.,206.);float2 H[5]={float2(38.,28.),float2(438.,64.),float2(252.,140.),float2(52.,172.),float2(446.,200.)};float2 e=p-O;float r=length(e);float ry=smoothstep(.45,.85,vn(float2(atan2(e.y,e.x)*9.,_Clock*.4)))*smoothstep(20.,120.,r)*exp(-r/240.);float g=exp(-r*r/16000.)*(1.05+.6*_Flash)+ry*.5;float3 bg=Haze(sc,g,p,352.);bg=lerp(bg,lerp(RED,CREAM,.30),ry*.40*smoothstep(350.,290.,p.y));bg=Floor(bg,p,g*.5,52.);put(c,bg,inS);
  [branch]if(p.y<352.){
  float4 far=G(_LayerC,uvA(p));Fig f=figure(p,(float2)0,1.);float me=smoothstep(.4,.6,far.a);float fa=f.a*max(box,f.free*step(-48.,p.y));Others(c,f,p,fa*(1.-smoothstep(.0,.1,far.a)));
  // дальние хвосты под ближними
  for(int i=4;i>=0;i--){float id=5.-float(i);float near=i<2?1.:i==2?.8:.55;float lag=smoothstep(float(i)*.07,float(i)*.07+.16,_Pulse);if(lag<.03)continue;float2 h=lerp(O,H[i],lag);float4 t=Tail(p,O,h,1.5+near,i<2?27.:i==2?22.:17.,i==0?14.:i==1?-14.:i==3?-8.:8.,float(i)*2.3);Ribbon(c,t,s0,i>2?.25:0.,.8);
    float2 s2=sh*near+(H[i]-h);if(i<3)put(c,lerp(BLACK,DEEP,.35),Rim(p+s2,2.2)*step(length((p-H[i])*float2(.62,1.)),66.)*s0*smoothstep(.6,1.,lag)*(i==2?0.:.9));float4 q=G(_LayerC,uvA(p+s2));float k=smoothstep(.09,.07,abs(q.r-(id*.2)))*step(.01,q.a);[branch]if(k<=0.)continue;Fig b=figure(p,s2,1.);float ma=b.a*k*smoothstep(.4,.6,q.a)*max(box,b.free*step(-48.,p.y))*smoothstep(.1,.5,lag);put(c,lerp(HotBody(b,p,G(_LayerA,uvA(p+s2)).b),FIRE,i>2?.18:0.),ma);}
  put(c,HOT,exp(-r*r/(160.+500.*_Flash))*inS);}
  Lit(c,FIRE,exp(-r/46.)*(.6+.6*_Flash)*inS);[branch]if(p.y<352.){Shards(c,p,H[0],normalize(O-H[0]),s0,1.);Shards(c,p,H[1],normalize(O-H[1]),s0,2.);}
#endif
}
#elif defined(FX_STARS)
// C: r срез, g кого режут, a отрезанная половина. Сюрикены считаются здесь: стальная звезда о четырёх лучах с отверстием, как в бою
float2 Orbit(float a,float row){float2 q=float2(cos(a)*(272.-20.*row),sin(a)*(58.+8.*row));float t=.085-.05*row;return float2(235.,118.+44.*row)+float2(q.x*cos(t)-q.y*sin(t),q.x*sin(t)+q.y*cos(t));}
void Blade(inout float4 c,float2 e,float R,float turn,float dim,float a){
  float r=length(e)/R;if(r>1.15)return;e.y*=1.10;float an=atan2(e.y,e.x)-turn+.30*r;float x=an/1.5707963,id=floor(x+.5),f=(x-id)*1.5707963;float along=r*cos(f),ac=r*sin(f);float t=clamp((along-.30)/.70,0.,1.);float w=.30*(1.-t)*(1.-.9*t*(1.-t));float s=min(w-abs(ac),1.-along);s=max(s,.36-r);float hole=r-.13;s=min(s,hole);float px=1./R;float in0=smoothstep(-px,px,s);put(c,BLACK*.8,smoothstep(-3.4*px,-1.6*px,s)*a);
  float dir=id*1.5707963+turn-.30*r;float sd=ac>0.?1.:-1.;float2 n2=float2(cos(dir+sd*1.35),sin(dir+sd*1.35));float3 n=normalize(float3(n2*.62,.80));if(r<.36&&r>.19)n=normalize(float3(e/R*1.6,.75));float3 L=normalize(float3(normalize(float2(-.45,.85)),.75));float3 Rf=reflect(float3(0,0,-1),n);float sky=smoothstep(-.25,.65,Rf.y),ax=smoothstep(-.5,.6,-Rf.x);float fl=smoothstep(.90,.985,dot(n,L));
  float3 H=normalize(normalize(float3(_Hand.xy-235.,300.))+float3(0,0,1));fl=max(fl,smoothstep(.93,.99,dot(n,H)));float v=.16+.70*sky*(.40+.60*ax);float3 k=lerp(lerp(BLACK,DEEP,.7),RED,smoothstep(.20,.42,v));k=lerp(k,FIRE,smoothstep(.45,.66,v));k=lerp(k,HOT,fl);k=lerp(k,HOT,smoothstep(3.2*px,1.2*px,min(s,abs(s)))*.9);k=lerp(k,BLACK,smoothstep(1.6*px,.4*px,abs(ac))*step(.36,r)*.35);put(c,lerp(k,DEEP,dim),in0*a);}
void Ring(inout float4 c,float2 p,float back,float a0){
  for(int row=1;row>=0;row--){float fr=float(row);int n=row==0?5:4;for(int i=0;i<n;i++){float sp=(row==0?1.55:-1.25);float a=_Clock*sp+float(i)*6.2831853/float(n)+fr*.5;float deep=sin(a);bool bk=deep>0.;if(bk!=(back>.5))continue;float2 at=Orbit(a,fr);if(length(p-Orbit(a-(sp>0.?.5:-.5),fr))>205.)continue;float R=lerp(44.,19.,deep*.5+.5)*(row==0?1.:.86);
    // след: дуга по той же орбите, к хвосту сужается
    float sg=sp>0.?1.:-1.;float2 q=p-Orbit(0.,fr)*0.;float best=1e3,ub=0.;float2 prev=at;for(int k=1;k<=9;k++){float u=float(k)/9.;float2 nx=Orbit(a-sg*u*1.05,fr);float tt;float e=seg(p,float4(prev,nx),tt);float uu=(float(k-1)+tt)/9.;float w=R*.20*pow(1.-uu,.85)*(.35+.65*smoothstep(0.,.10,uu));if(e-w<best){best=e-w;ub=uu;}prev=nx;}
    put(c,lerp(HOT,CREAM,ub),Edge(best)*pow(max(1.-ub,0.),.45)*a0*(bk?.55:.95));
    Blade(c,p-at,R,-_Clock*sg*15.+float(i),bk?.35:0.,a0);}}}
void Art(inout float4 c,float2 p,float3 sc,float inS,float box,float so,float px){
  float2 e=(p-float2(235.,130.))*float2(.62,1.25);float g=exp(-dot(e,e)/24000.)*(.95+.35*_Flash);float an=atan2(e.y,e.x),r=length(e);float wh=smoothstep(.62,.88,vn(float2(an*4.+_Clock*2.2,r*.045)))*smoothstep(210.,110.,r)*smoothstep(30.,90.,r);float3 bg=Haze(sc,g,p,350.);bg=lerp(bg,lerp(RED,CREAM,.25),wh*.38*smoothstep(345.,270.,p.y));bg=Floor(bg,p,g*.6,58.);put(c,bg,inS);
  [branch]if(p.y<352.){
  float s0=max(inS,smoothstep(58.,40.,so)*step(-46.,p.y));Ring(c,p,1.,s0);
  float sl=1.-exp(-_Pulse*3.);float4 q0=G(_LayerC,uvA(p));Fig f=figure(p,(float2)0,1.);float fa=f.a*max(box,f.free*step(-46.,p.y));float3 k=f.c;k=lerp(k,HOT,smoothstep(.35,.65,q0.r)*.0);float cp=smoothstep(.35,.65,q0.r);k=lerp(k,lerp(BLACK,DEEP,.45),cp);put(c,k,fa);
  // светлый росчерк по каждому срезу
  float4 cuts[3]={float4(60.,216.,228.,118.),float4(296.,178.,446.,214.),float4(196.,168.,330.,96.)};for(int i=0;i<3;i++){float t;float d=seg(p,cuts[i],t);float ph=frac(_Clock*.45+float(i)*.37);float on=exp(-ph*5.);on=lerp(.35,on,_On);float w=lerp(.8,4.2,on)*(4.*t*(1.-t));put(c,HOT,Edge(d-w)*smoothstep(.0,.15,on+.1)*s0*clamp(on*1.6,0.,1.));Lit(c,CREAM,exp(-d/9.)*on*.5*s0*(4.*t*(1.-t)));
    for(int j=0;j<5;j++){float fj=float(j)+float(i)*7.;float2 o=lerp(cuts[i].xy,cuts[i].zw,.25+.5*h1(fj));float2 v=float2((h1(fj+3.)-.5)*150.,90.+90.*h1(fj+5.));float2 s=o+v*ph*1.6-float2(0.,230.)*ph*ph*1.4;put(c,BLACK,Edge(Drop(p-s,normalize(v-float2(0.,400.)*ph),2.4+2.*h1(fj+1.),3.))*s0*(1.-smoothstep(.55,.8,ph))*_On);}}
  Ring(c,p,0.,s0);}
  Lit(c,FIRE,g*.05*inS+_Flash*.15*inS);
}
#elif defined(FX_ECHO)
// C: r который призрак (0,25 самый ранний, 1 последний), g срез, b последний, a призраки
float Sickle(float2 p,float2 at,float2 rad,float tilt,float from,float to,float fat,out float along){float2 q=p-at;q=float2(q.x*cos(tilt)+q.y*sin(tilt),-q.x*sin(tilt)+q.y*cos(tilt))/rad;float a=atan2(q.y,q.x);along=(a-from)/(to-from);float w=fat*pow(max(along,0.),1.2)*smoothstep(1.02,.90,along);return along<0.||along>1.02?-1.:w-abs(length(q)-1.+w*.55);}
void Art(inout float4 c,float2 p,float3 sc,float inS,float box,float so,float px){
  float pu=_Pulse,live=step(pu,8.);float2 e=p-float2(330.,150.);float g=exp(-dot(e*float2(.55,1.),e*float2(.55,1.))/22000.)*(.85+.5*_Flash);float3 bg=Haze(sc,g,p,350.);float2 dk=(p-float2(130.,96.))*float2(.8,1.);bg=lerp(bg,lerp(BLACK,DEEP,.75),smoothstep(.12,.75,exp(-dot(dk,dk)/15000.)+dots(p,6.2)*.5-.12)*.85);bg=Floor(bg,p,g*.6,54.);put(c,bg,inS);float s0=max(inS,smoothstep(58.,36.,so)*step(-46.,p.y));
  [branch]if(p.y<352.){
  Fig f=figure(p,(float2)0,1.);float4 q=G(_LayerC,uvA(p));float gh=smoothstep(.4,.6,q.a);float fa=f.a*max(box,f.free*step(-46.,p.y));float3 k=lerp(f.c,lerp(BLACK,DEEP,.4),smoothstep(.35,.65,q.g));put(c,k,fa*(1.-gh));
  // следы взмахов, по одному на призрака: вспыхивают один за другим
  for(int i=0;i<2;i++){float t=pu-.70-float(i)*.26,on=lerp(i==1?1.:0.,(exp(-max(t,0.)*1.6)+(i==1?.45:.06))*step(0.,t),live),sw=lerp(1.,smoothstep(-.02,.16,t),live);float al;float2 at=i==1?float2(338.,118.):float2(168.,196.),rd=i==1?float2(222.,84.):float2(142.,102.);float to=i==1?-.10:.86;float s=Sickle(p,at,rd,i==1?-.08:0.,i==1?2.30:2.85,lerp(i==1?2.2:2.75,to,sw),i==1?.34:.22,al);float w=clamp(1.3*gPx/min(rd.x,rd.y),.004,.02);float in0=smoothstep(-w,w,s),ed=smoothstep(-w*3.6,-w*1.6,s);
    float2 q=(p-at)/rd;float rr=length(q);float outer=smoothstep(.80,1.02,rr);float hair=step(.42,vn(float2(al*2.5,rr*46.)));float a0=clamp(on,0.,1.)*smoothstep(.02,.55,al)*s0;put(c,BLACK,ed*a0*.55*smoothstep(.3,.8,al));put(c,lerp(lerp(RED,FIRE,.6),lerp(CREAM,HOT,outer),smoothstep(.25,.8,al+outer*.35)),in0*a0*lerp(.35+.45*hair,1.,smoothstep(.55,.95,outer*al+.18)));Lit(c,CREAM,in0*on*.14*inS);}
  // призраки: чем раньше, тем прозрачнее. По очереди загораются
  float id=q.r*4.;float t=pu-(id-1.)*.26;float wk=lerp(.0,exp(-max(t,0.)*2.4)*step(0.,t),live);float al2=lerp(.66,1.,clamp((id-1.)/3.,0.,1.));float fr=pow(1.-f.n.z,1.4);float ink=G(_LayerA,uvA(p)).b;
  float sh=smoothstep(.16,.44,f.v);float3 w3=lerp(lerp(RED,FIRE,.55),CREAM,sh);w3=lerp(w3,HOT,smoothstep(.40,.62,f.v));float lst=smoothstep(3.6,3.9,id);w3=lerp(w3,lerp(lerp(RED,FIRE,.35),w3,smoothstep(.20,.46,f.v*(.6+.5*f.n.z))),lst);w3=lerp(w3,HOT,clamp(fr*lerp(1.2,.7,lst)+wk*lerp(.8,.14,lst),0.,1.));w3=lerp(w3,lerp(BLACK,DEEP,.8),ink*(1.-wk*lerp(.7,.15,lst))*.92);float sc2=.90+.10*step(.5,frac(p.y*.16-_Clock*1.4));w3=lerp(w3,lerp(lerp(DEEP,RED,.85),w3,clamp(fr*1.9+sh*.55,0.,1.)),(1.-lst)*(1.-wk)*.8);float ga=lerp(al2*lerp(.72,1.,clamp(fr*1.6+ink+sh*.3,0.,1.)),1.,max(wk*.75,smoothstep(3.6,3.9,id)));put(c,w3*lerp(sc2,1.,smoothstep(3.6,3.9,id)),f.a*gh*max(box,f.free*step(-46.,p.y))*ga);Lit(c,CREAM,wk*lerp(.22,.05,lst)*gh*fa);
  for(int j=0;j<14;j++){float fj=float(j),pr=1.2+h1(fj)*1.3,u=frac(_Clock/pr+h1(fj+4.)),n=floor(_Clock/pr+h1(fj+4.));float2 s=float2(20.+h1(fj+n*5.)*420.,30.+h1(fj+n*3.)*180.)+float2(-46.*u,20.*u);put(c,HOT,Edge(Drop(p-s,float2(-.92,.39),.9+h1(fj),6.*(1.-u)))*sin(u*3.1416)*.8*s0*_On);}}
  Lit(c,HOT,_Flash*.10*inS);
}
#else
void Art(inout float4 c,float2 p,float3 sc,float inS,float box,float so,float px){} // вершинная часть собирается без ключей, без этой заглушки карточки розовые
#endif
