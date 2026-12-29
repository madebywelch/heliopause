using System; using System.Linq; using System.Collections.Generic; using System.Threading.Tasks; using UnityEngine; using Heliopause; using P=Heliopause.GroundKit.Part;
// The portable pump and drill, whole and at work, with a figure 1.8 m tall beside them.
static partial class View {
 static readonly Dictionary<string,int> count=new();
 static void Put(Geo g,string name,FreightCasting c,Vector3 at,Quaternion q){
  var ms=Enumerable.Range(0,13).Select(i=>new Material{id=i}).ToArray(); var mesh=c.Finish(name,ms,out var used);
  int tri=mesh.t.Sum(t=>t.Length/3),bad=0;
  foreach(var t in mesh.t) for(int i=0;i<t.Length;i+=3){var A=mesh.v[t[i]];var B=mesh.v[t[i+1]];var C=mesh.v[t[i+2]];var f=Vector3.Cross(B-A,C-A);if(f.magnitude>2e-7f&&Vector3.Dot(f.normalized,(mesh.n[t[i]]+mesh.n[t[i+1]]+mesh.n[t[i+2]]).normalized)<-.2f)bad++;}
  if(count.TryAdd(name,tri)){ Vector3 lo=new(9,9,9),hi=new(-9,-9,-9); foreach(var v in mesh.v){lo=new(MathF.Min(lo.x,v.x),MathF.Min(lo.y,v.y),MathF.Min(lo.z,v.z));hi=new(MathF.Max(hi.x,v.x),MathF.Max(hi.y,v.y),MathF.Max(hi.z,v.z));}
   Console.WriteLine($"{name,-12} triangles {tri,6} backward {bad} nan {mesh.v.Any(v=>float.IsNaN(v.x+v.y+v.z))||mesh.n.Any(v=>float.IsNaN(v.x+v.y+v.z))} box {lo.x*1000:F0} {lo.y*1000:F0} {lo.z*1000:F0} .. {hi.x*1000:F0} {hi.y*1000:F0} {hi.z*1000:F0}"); }
  Add(g,mesh.v.Select(v=>at+q*v).ToArray(),mesh.n.Select(v=>q*v).ToArray(),mesh.t.Select((t,i)=>(t,used[i].id switch{8=>11,9=>12,var k=>k})));
 }
 static void Put(Geo g,P part,Vector3 at,Quaternion q)=>Put(g,part.ToString(),HeldTools.Draw(part),at,q);
 static void Floor(Geo g){ const int N=60; const float S=12; int s=g.v.Count; for(int j=0;j<=N;j++)for(int i=0;i<=N;i++){g.v.Add(new((i/(float)N-.5f)*S,0,(j/(float)N-.5f)*S));g.n.Add(Vector3.up);} for(int j=0;j<N;j++)for(int i=0;i<N;i++){int a=s+j*(N+1)+i;g.t.Add((a,a+N+1,a+1,13));g.t.Add((a+1,a+N+1,a+N+2,13));} }
 static void Drill(Geo g,Vector3 o,float open,float feed){
  void At(P p,Vector3 v,Quaternion q)=>Put(g,p,o+v,q);
  At(P.Crown,new(0,GroundKit.Hinge,0),Quaternion.identity);
  for(int i=0;i<3;i++){At(i==0?P.ChuteLeg:P.HandledLeg,GroundKit.LegTop(i),GroundKit.LegTurn(i,open));At(P.Foot,GroundKit.LegFoot(i,open),GroundKit.LegTurn(i,open));}
  At(P.Drum,GroundKit.DrumPin(open),Quaternion.identity);At(P.Chute,GroundKit.ChutePin(open),GroundKit.ChuteTurn(open));
  float h=GroundKit.HeadHeight(open,feed);At(P.Head,new(0,h,0),Quaternion.identity);At(P.Spindle,new(0,h,0),Quaternion.identity);At(P.Table,default,Quaternion.identity);
  if(open>.5f){At(P.Rod,new(0,h-GroundKit.ChuckEnd,0),Quaternion.identity);if(feed<.5f)At(P.Bit,new(0,h-GroundKit.ChuckEnd-1,0),Quaternion.identity);}
  var path=new List<Vector3>();GroundKit.Hang(path,GroundKit.HeadOutlet(open,feed),GroundKit.DrumInlet(open),GroundKit.FeedLength,48,1-open);Put(g,"Feed hose",HeldTools.DrawHose(path,GroundKit.FeedRadius,true),o,Quaternion.identity);
  GroundKit.Hang(path,GroundKit.LeadTop,GroundKit.LeadHead(open,feed),GroundKit.LeadLength,48);Put(g,"Lead",HeldTools.DrawHose(path,GroundKit.LeadRadius,false),o,Quaternion.identity);
 }
 static void Kit(string o){ var I=Quaternion.identity; var jobs=new List<(string n,Geo g,Vector3 eye,Vector3 at,float fov)>();
  Geo New(){var g=new Geo();Floor(g);return g;}
  var pump=New();Put(pump,P.Pump,default,I);Put(pump,P.Caps,default,I);
  var pc=new Vector3(0,.17f,0);foreach(var (n,w) in new[]{("front",new Vector3(.75f,.45f,1)),("back",new Vector3(-.7f,.5f,-1)),("left",new Vector3(-1,.3f,.5f))})jobs.Add(("pump-"+n,pump,pc+w.normalized*1.0f,pc,36));
  var coil=New();Put(coil,P.Coil,new(-.4f,0,0),I);Put(coil,P.Roll,new(.45f,0,0),Quaternion.Euler(0,20,0));jobs.Add(("coil-roll",coil,new(.5f,1.0f,1.9f),new(0,.22f,0),38));
  foreach(float f in new[]{0f,.5f,1}){var t=New();Put(t,"Tank "+f,HeldTools.DrawTank(f),default,Quaternion.Euler(0,-60,0));jobs.Add(($"tank-{f*10:F0}",t,new(1.3f,1.55f,2.9f),new(0,.1f,0),46));}
  var up=New();Drill(up,default,1,.05f);Put(up,P.Rack,new(-1,0,.2f),Quaternion.Euler(0,60,0));
  jobs.Add(("drill-up",up,new(1.5f,1.5f,2.6f),new(-.05f,.72f,.1f),40));jobs.Add(("drill-back",up,new(-1.5f,1.7f,-2.4f),new(0,.75f,0),40));jobs.Add(("drill-head",up,new(.9f,1.7f,1.1f),new(0,1.35f,0),38));jobs.Add(("drill-drum",up,new(.9f,1.0f,1.6f),new(0,.65f,.55f),40));
  var bit=New();Put(bit,P.Bit,new(0,.3f,0),Quaternion.Euler(130,0,0));Put(bit,P.Rod,new Vector3(0,.3f,0)+Quaternion.Euler(130,0,0)*Vector3.up,Quaternion.Euler(130,0,0));jobs.Add(("bit",bit,new(.25f,.5f,.6f),new(0,.3f,0),40));
  var low=New();Drill(low,default,1,.9f);jobs.Add(("drill-low",low,new(1.5f,1.5f,2.6f),new(0,.72f,.1f),40));jobs.Add(("drill-table",low,new(.55f,.6f,.95f),new(0,.15f,0),40));
  var shut=New();Drill(shut,default,0,0);jobs.Add(("drill-shut-side",shut,new(2.1f,1.2f,-.9f),new(0,.76f,.05f),44));jobs.Add(("drill-shut",shut,new(1.3f,1.2f,2.0f),new(0,.76f,.05f),44));
  Parallel.ForEach(jobs,j=>Shoot($"{o}/{j.n}.png",j.g,j.eye,j.at,j.fov));
 }
}
