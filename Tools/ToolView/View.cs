using System; using System.IO; using System.IO.Compression; using System.Linq; using System.Collections.Generic; using System.Threading.Tasks; using UnityEngine; using Heliopause;
static partial class View {
 // colour linear, metal, smooth
 static readonly (uint hex,float m,float s)[] F={(0x262729,.04f,.28f),(0x535757,.66f,.48f),(0xe2dac4,.1f,.46f),(0xeb8725,.16f,.41f),(0xbac2c3,.78f,.64f),(0x062127,.08f,.22f),(0x2985a3,.22f,.48f),(0x164967,.44f,.94f),(0xb9ab88,0,.16f),(0xfff1d2,0,.8f),(0x8a8f96,0,.2f),(0x51605a,0,.23f),(0xb0641c,0,.2f),(0x6b5c45,0,.05f),(0x3a4a50,0,.9f),(0x59e6d9,0,.8f),(0x2c667c,.2f,.5f),(0xeee8da,0,.72f),(0x52d6ff,0,.8f),(0x164967,.44f,.94f),(0xbac2c3,.78f,.64f)};
 static float Lin(int c)=>MathF.Pow(c/255f,2.2f);
 static Vector3 Sky(Vector3 d,float rough){ float h=d.y; float k=Math.Clamp(h/(.15f+rough)+.5f,0,1); var g=new Vector3(.16f,.15f,.12f); var s=new Vector3(.55f,.68f,.85f)*(1.15f-.35f*Math.Clamp(h,0,1)); return g*(1-k)+s*k; }
 static readonly Vector3 Sun=new Vector3(-.5f,.75f,-.35f).normalized;
 class Geo { public List<Vector3> v=new(),n=new(); public List<Vector2> uv=new(); public List<(int a,int b,int c,int m)> t=new(); }
 static void Add(Geo g,Vector3[] v,Vector3[] n,IEnumerable<(int[] t,int m)> subs,Vector2[] uv=null){ int s=g.v.Count; g.v.AddRange(v); while(g.uv.Count<s)g.uv.Add(default); if(uv!=null)g.uv.AddRange(uv); g.n.AddRange(n); foreach(var (t,m) in subs) for(int i=0;i<t.Length;i+=3) g.t.Add((t[i]+s,t[i+1]+s,t[i+2]+s,m)); }
 static (Vector3[] v,Vector3[] n,int[] t) Glove(string path){
  using var i=new BinaryReader(new GZipStream(File.OpenRead(path),CompressionMode.Decompress)); Vector3 P()=>new(i.ReadSingle(),i.ReadSingle(),i.ReadSingle()); Quaternion Q()=>new(i.ReadSingle(),i.ReadSingle(),i.ReadSingle(),i.ReadSingle());
  i.ReadUInt32(); int c=i.ReadInt32(),B=i.ReadInt32(),S=i.ReadInt32(); var v=new Vector3[c];var n=new Vector3[c];var w=new (int a,int b,float w)[c];
  for(int k=0;k<c;k++){v[k]=P();n[k]=P();w[k]=(i.ReadByte(),i.ReadByte(),i.ReadSingle());}
  var tri=new List<int>(); for(int f=0;f<7;f++){int m=i.ReadInt32();for(int k=0;k<m;k++)tri.Add(i.ReadUInt16());}
  var J=new Vector3[15]; for(int k=0;k<15;k++)J[k]=P(); var W=P(); Vector3 grip=default; var mix=new Quaternion[15];
  for(int s=0;s<S;s++){var p=P();Q();var b=new Quaternion[15];for(int k=0;k<15;k++)b[k]=Q(); if(s==2){grip=p;mix=b;}}
  var T=new (Quaternion q,Vector3 f,Vector3 t)[33]; Quaternion Half(Quaternion q)=>Quaternion.Slerp(Quaternion.identity,q,.5f);
  for(int k=0;k<3;k++)T[k]=(Quaternion.identity,W,W);
  for(int d=0;d<5;d++){var q=Quaternion.identity;var to=J[3*d];for(int j=3*d;j<3*d+3;j++){T[3+2*j]=(q*Half(mix[j]),J[j],to);q=q*mix[j];T[4+2*j]=(q,J[j],to);if(j<3*d+2)to+=q*(J[j+1]-J[j]);}}
  var o=new Vector3[c];var on=new Vector3[c];
  for(int k=0;k<c;k++){var a=T[w[k].a];var b=T[w[k].b];float x=w[k].w;o[k]=(b.q*(v[k]-b.f)+b.t)*(1-x)+(a.q*(v[k]-a.f)+a.t)*x-grip;on[k]=((b.q*n[k])*(1-x)+(a.q*n[k])*x).normalized;}
  return (o,on,tri.ToArray()); }
 internal static byte[] Png(int w,int h,byte[] rgb){ var ms=new MemoryStream(); ms.Write(new byte[]{137,80,78,71,13,10,26,10}); uint[] T=new uint[256]; for(uint n=0;n<256;n++){uint c=n;for(int k=0;k<8;k++)c=(c&1)!=0?0xEDB88320^(c>>1):c>>1;T[n]=c;}
  void Chunk(string t,byte[] d){ var b=System.Text.Encoding.ASCII.GetBytes(t).Concat(d).ToArray(); uint c=~0u; foreach(var x in b)c=T[(c^x)&255]^(c>>8); c=~c; void I(uint x)=>ms.Write(new[]{(byte)(x>>24),(byte)(x>>16),(byte)(x>>8),(byte)x}); I((uint)d.Length); ms.Write(b); I(c);}
  byte[] BE(int x)=>new[]{(byte)(x>>24),(byte)(x>>16),(byte)(x>>8),(byte)x}; Chunk("IHDR",BE(w).Concat(BE(h)).Concat(new byte[]{8,2,0,0,0}).ToArray());
  var raw=new MemoryStream(); using(var z=new ZLibStream(raw,CompressionLevel.Fastest,true)) for(int y=0;y<h;y++){z.WriteByte(0);z.Write(rgb,y*w*3,w*3);} Chunk("IDAT",raw.ToArray()); Chunk("IEND",new byte[0]); return ms.ToArray(); }
 static void Shoot(string file,Geo g,Vector3 eye,Vector3 at,float fov){ const int W=1280,H=860,A=2; int w=W*A,h=H*A; var f=(at-eye).normalized; var r=Vector3.Cross(Vector3.up,f).normalized; var u=Vector3.Cross(f,r); float k=h*.5f/MathF.Tan(fov*MathF.PI/360);
  var z=new float[w*h]; Array.Fill(z,1e9f); var id=new int[w*h]; Array.Fill(id,-1); var ba=new float[w*h]; var bb=new float[w*h]; var p=g.v.Select(v=>{var d=v-eye;float q=Vector3.Dot(d,f);return new Vector3(w*.5f+Vector3.Dot(d,r)/q*k,h*.5f-Vector3.Dot(d,u)/q*k,q);}).ToArray();
  for(int t=0;t<g.t.Count;t++){var (ia,ib,ic,m)=g.t[t];var a=p[ia];var b=p[ib];var c=p[ic]; if(a.z<.02f||b.z<.02f||c.z<.02f)continue; float area=(b.x-a.x)*(c.y-a.y)-(b.y-a.y)*(c.x-a.x); if(area<=0)continue;
   int x0=Math.Max(0,(int)MathF.Min(a.x,MathF.Min(b.x,c.x))),x1=Math.Min(w-1,(int)MathF.Max(a.x,MathF.Max(b.x,c.x))+1),y0=Math.Max(0,(int)MathF.Min(a.y,MathF.Min(b.y,c.y))),y1=Math.Min(h-1,(int)MathF.Max(a.y,MathF.Max(b.y,c.y))+1);
   for(int y=y0;y<=y1;y++)for(int x=x0;x<=x1;x++){float px=x+.5f,py=y+.5f; float wb=((px-a.x)*(c.y-a.y)-(py-a.y)*(c.x-a.x))/area,wc=((b.x-a.x)*(py-a.y)-(b.y-a.y)*(px-a.x))/area,wa=1-wb-wc; if(wa<0||wb<0||wc<0)continue; float iz=wa/a.z+wb/b.z+wc/c.z,d=1/iz; int i=y*w+x; if(d<z[i]){z[i]=d;id[i]=t;ba[i]=wb/b.z*d;bb[i]=wc/c.z*d;}}}
  var o=new Vector3[w*h]; Parallel.For(0,h,y=>{for(int x=0;x<w;x++){int i=y*w+x; if(id[i]<0){o[i]=new(.33f,.40f,.44f);continue;} var (ia,ib,ic,m)=g.t[id[i]];var n=(g.n[ia]*(1-ba[i]-bb[i])+g.n[ib]*ba[i]+g.n[ic]*bb[i]).normalized;
    var dir=(f+r*((x+.5f-w*.5f)/k)-u*((y+.5f-h*.5f)/k)).normalized; var (hex,me,sm)=F[m]; var col=new Vector3(Lin((int)(hex>>16&255)),Lin((int)(hex>>8&255)),Lin((int)(hex&255))); if(m==17){var t=g.uv[ia]*(1-ba[i]-bb[i])+g.uv[ib]*ba[i]+g.uv[ic]*bb[i];var q=HeldTools.Glaze(t);col=new(col.x*q.x,col.y*q.y,col.z*q.z);} if(m==18){o[i]=col*1.6f;continue;} float ro=(1-sm)*(1-sm);
    float ao=0; int cnt=0; for(int s=0;s<20;s++){float an=s*2.4f+((x*7+y*13)%5)*.6f,R=(4+s*2.6f)*A*.45f/z[i]*.5f; int X=x+(int)(MathF.Cos(an)*R),Y=y+(int)(MathF.Sin(an)*R); if(X<0||Y<0||X>=w||Y>=h)continue; cnt++; float dz=z[i]-z[Y*w+X]; var q=dir; if(dz>.0008f&&dz<.05f)ao+=1; } float occ=1-.8f*ao/Math.Max(1,cnt);
    var re=dir-n*(2*Vector3.Dot(dir,n)); float nv=Math.Max(0,-Vector3.Dot(n,dir)),nl=Math.Max(0,Vector3.Dot(n,Sun)); var hv=(Sun-dir).normalized; float nh=Math.Max(0,Vector3.Dot(n,hv)),a2=Math.Max(.002f,ro*ro),den=nh*nh*(a2-1)+1,spec=a2/(MathF.PI*den*den)*.25f; float fr=MathF.Pow(1-nv,5)*(1-ro)*.6f;
    var f0=new Vector3(.04f,.04f,.04f)*(1-me)+col*me; var amb=Sky(n,1); var env=Sky(re,ro); Vector3 M(Vector3 a,Vector3 b)=>new(a.x*b.x,a.y*b.y,a.z*b.z);
    var c0=M(col*(1-me),amb*.55f+new Vector3(1,.93f,.8f)*(nl*1.5f*(.4f+.6f*occ)))+M(f0+new Vector3(fr,fr,fr),env)+M(f0,new Vector3(1,.93f,.8f))*(spec*nl*3); o[i]=c0*(occ*.9f+.1f); }});
  var rgb=new byte[W*H*3]; for(int y=0;y<H;y++)for(int x=0;x<W;x++){Vector3 s=default;for(int b=0;b<A*A;b++){var c=o[(y*A+b/A)*w+x*A+b%A];s+=new Vector3(c.x/(1+c.x*.35f),c.y/(1+c.y*.35f),c.z/(1+c.z*.35f));}s*=1f/(A*A);int i=(y*W+x)*3;rgb[i]=G(s.x);rgb[i+1]=G(s.y);rgb[i+2]=G(s.z);} File.WriteAllBytes(file,Png(W,H,rgb)); }
 static byte G(float x)=>(byte)Math.Clamp(MathF.Pow(MathF.Max(0,x),1/2.2f)*255,0,255);
 // Inside test of the glove by winding number, for the points of the tool and the reverse.
 static float Wind(Vector3 p,Vector3[] v,int[] t){double s=0;for(int i=0;i<t.Length;i+=3){var a=v[t[i]]-p;var b=v[t[i+1]]-p;var c=v[t[i+2]]-p;float la=a.magnitude,lb=b.magnitude,lc=c.magnitude;s+=2*Math.Atan2(Vector3.Dot(a,Vector3.Cross(b,c)),la*lb*lc+Vector3.Dot(a,b)*lc+Vector3.Dot(b,c)*la+Vector3.Dot(c,a)*lb);}return (float)(s/(4*Math.PI));}
 static void Main(string[] a){ string o=a[0]; if(a.Length>2&&a[2]=="ground"){Kit(o);return;} if(a.Length>2&&a[2]=="ceramic"){HeldTools.Glaze($"{o}/MultiToolShell.png");return;} var gl=Glove(a[1]); bool all=a.Length<3;
  foreach(string nm in all?new[]{"builder","hose","monocular","scanner","foam","lamp","air","kit","box","canister","refill"}:a.Skip(2)){ bool hose=nm=="hose"; var ms=Enumerable.Range(0,21).Select(i=>new Material{id=i}).ToArray(); var sw=System.Diagnostics.Stopwatch.StartNew(); var mesh=HeldTools.Make(nm,ms,out var used); Console.WriteLine($"drawn in {sw.Elapsed.TotalMilliseconds:F0} ms");
   var subs=mesh.t.Select((t,i)=>(t,used[i].id)).ToList(); int bad=0; foreach(var (t,_) in subs) for(int i=0;i<t.Length;i+=3){var A=mesh.v[t[i]];var B=mesh.v[t[i+1]];var C=mesh.v[t[i+2]];var fn=Vector3.Cross(B-A,C-A);if(fn.magnitude>2e-7f&&Vector3.Dot(fn.normalized,(mesh.n[t[i]]+mesh.n[t[i+1]]+mesh.n[t[i+2]]).normalized)<-.2f)bad++;}
   Vector3 lo=new(9,9,9),hi=new(-9,-9,-9); foreach(var v in mesh.v){lo=new(MathF.Min(lo.x,v.x),MathF.Min(lo.y,v.y),MathF.Min(lo.z,v.z));hi=new(MathF.Max(hi.x,v.x),MathF.Max(hi.y,v.y),MathF.Max(hi.z,v.z));}
   Console.WriteLine($"{nm} triangles {mesh.t.Sum(t=>t.Length/3)} vertices {mesh.v.Length} finishes {used.Length} backward {bad} box {lo.x*1000:F0} {lo.y*1000:F0} {lo.z*1000:F0} .. {hi.x*1000:F0} {hi.y*1000:F0} {hi.z*1000:F0}");
   if(float.IsNaN(mesh.v.Sum(v=>v.x+v.y+v.z)+mesh.n.Sum(v=>v.x+v.y+v.z)))Console.WriteLine("NAN");
   var g=new Geo(); Add(g,mesh.v,mesh.n,subs,mesh.uv); var bail=nm=="box"?new Vector3(0,.162f,0):default; var tip=nm=="box"?Quaternion.Euler(0,0,90):nm=="canister"?Quaternion.Euler(12,0,0)*Quaternion.Euler(0,0,90):Quaternion.identity; var rv=gl.v.Select(v=>tip*v+bail).ToArray(); var hands=new List<(string,Vector3[],int[])>{("right",rv,gl.t)}; Add(g,rv,gl.n.Select(v=>tip*v).ToArray(),new[]{(gl.t,10)});
   if(hose){var q=MoverRig.Hold;var lv=gl.v.Select(v=>q*new Vector3(-v.x,v.y,v.z)+MoverRig.Fore).ToArray();var ln=gl.n.Select(v=>q*new Vector3(-v.x,v.y,v.z)).ToArray();var lt=(int[])gl.t.Clone();for(int i=0;i<lt.Length;i+=3)(lt[i],lt[i+1])=(lt[i+1],lt[i]);Add(g,lv,ln,new[]{(lt,10)});hands.Add(("left",lv,lt));}
   foreach(var (hn,hv,ht) in hands){ Vector3 l2=new(9,9,9),h2=new(-9,-9,-9);foreach(var v in hv){l2=new(MathF.Min(l2.x,v.x),MathF.Min(l2.y,v.y),MathF.Min(l2.z,v.z));h2=new(MathF.Max(h2.x,v.x),MathF.Max(h2.y,v.y),MathF.Max(h2.z,v.z));}
    Console.WriteLine($"  {hn} glove box {l2.x*1000:F0} {l2.y*1000:F0} {l2.z*1000:F0} .. {h2.x*1000:F0} {h2.y*1000:F0} {h2.z*1000:F0}");
    var org=hn=="left"?MoverRig.Fore:bail; var inv=Quaternion.Inverse(hn=="left"?MoverRig.Hold:tip); var uniq=mesh.v.Where(v=>v.x>l2.x&&v.y>l2.y&&v.z>l2.z&&v.x<h2.x&&v.y<h2.y&&v.z<h2.z).Distinct().ToArray(); var ins=new System.Collections.Concurrent.ConcurrentBag<(Vector3 p,float d)>();
    Parallel.ForEach(uniq,p=>{var loc=(inv*(p-org))*1000; if(MathF.Abs(loc.x)<=17.6f&&MathF.Abs(loc.z)<=22.1f&&MathF.Abs(loc.y)<57)return; if(MathF.Abs(Wind(p,hv,ht))>.5f){float d=hv.Min(q=>(q-p).magnitude);ins.Add((p*1000,d*1000));}});
    Console.WriteLine($"  {hn} glove: {ins.Count} of {uniq.Length} points of the tool inside it, deepest {(ins.Count>0?ins.Max(x=>x.d):0):F1} mm"); foreach(var (p,d) in ins.OrderByDescending(x=>x.d).Take(6))Console.WriteLine($"    {p.x:F0} {p.y:F0} {p.z:F0}   {d:F1}"); }
   var mid=hose?new Vector3(-.03f,.09f,.08f):new Vector3(0,.05f,nm=="builder"?.06f:.02f); float R=hose?.78f:.56f; if(nm=="box"){mid=default;R=.95f;} if(nm=="canister"){mid=new(.01f,-.2f,0);R=.98f;} if(nm=="refill")mid=new(0,.06f,0);
   var views=new List<(string n,Vector3 w)>{("left",new(-1,.35f,-.25f)),("right",new(1,.35f,.1f)),("front",new(-.55f,.3f,1)),("back",new(-.35f,.45f,-1))};
   if(nm.StartsWith("claw")){views.Add(("joint",new(-.5f,.25f,1)));views.Add(("face",new(-.72f,.34f,-.62f)));views.Add(("side",new(-1,.05f,.05f)));
    // The pose of HeldTools.InstrumentPose at 60 degrees, seen from the eye.
    var turn=Quaternion.Euler(-8,-27,0);var held=new Geo{t=g.t,uv=g.uv};foreach(var v in g.v)held.v.Add(new Vector3(.225f,-.237f,.42f)+turn*(v*.92f));foreach(var v in g.n)held.n.Add(turn*v);
    Shoot($"{o}/{nm}-eye.png",held,default,new(.61f,-.35f,1),27);mid=new(0,.11f,.03f);R=.36f;}
   // The pose of HeldTools.Tick at 60 degrees, seen from the eye.
   if(nm=="foam"){var c=new Vector3(.1976f,-.070f,.385f);var turn=Quaternion.LookRotation(c)*Quaternion.Euler(-2,-27,2);var held=new Geo{t=g.t,uv=g.uv};foreach(var v in g.v)held.v.Add(c+turn*((v-new Vector3(0,.125f,0))*1.1f));foreach(var v in g.n)held.n.Add(turn*v);Shoot($"{o}/foam-eye.png",held,default,new(.1976f,-.09f,.385f),40);}
   Parallel.ForEach(views,x=>Shoot($"{o}/{nm}-{x.n}.png",g,mid+x.w.normalized*R,mid,42)); }
 } }
