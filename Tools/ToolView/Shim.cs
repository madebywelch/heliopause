using System; using System.Collections.Generic;
namespace UnityEngine.Rendering { public enum IndexFormat{UInt16,UInt32} }
namespace UnityEngine {
public struct Vector2 { public float x,y; public Vector2(float a,float b){x=a;y=b;}
 public static Vector2 operator+(Vector2 a,Vector2 b)=>new(a.x+b.x,a.y+b.y); public static Vector2 operator-(Vector2 a,Vector2 b)=>new(a.x-b.x,a.y-b.y);
 public static Vector2 operator*(Vector2 a,float s)=>new(a.x*s,a.y*s); public static Vector2 operator*(float s,Vector2 a)=>a*s;
 public static bool operator==(Vector2 a,Vector2 b)=>(a-b).sqrMagnitude<1e-10f; public static bool operator!=(Vector2 a,Vector2 b)=>!(a==b);
 public override bool Equals(object o)=>o is Vector2 v&&v==this; public override int GetHashCode()=>0;
 public float sqrMagnitude=>x*x+y*y; public float magnitude=>MathF.Sqrt(sqrMagnitude); public Vector2 normalized{get{var m=magnitude;return m>1e-5f?this*(1/m):default;}}
 public static float Dot(Vector2 a,Vector2 b)=>a.x*b.x+a.y*b.y; public static implicit operator Vector2(Vector3 v)=>new(v.x,v.y);}
public struct Vector3 { public float x,y,z; public Vector3(float a,float b,float c=0){x=a;y=b;z=c;}
 public static Vector3 up=>new(0,1,0); public static Vector3 right=>new(1,0,0); public static Vector3 forward=>new(0,0,1); public static Vector3 back=>new(0,0,-1); public static Vector3 left=>new(-1,0,0); public static Vector3 down=>new(0,-1,0); public static Vector3 Lerp(Vector3 a,Vector3 b,float t)=>a+(b-a)*Mathf.Clamp01(t); public static Vector3 zero=>default;
 public static Vector3 operator+(Vector3 a,Vector3 b)=>new(a.x+b.x,a.y+b.y,a.z+b.z); public static Vector3 operator-(Vector3 a,Vector3 b)=>new(a.x-b.x,a.y-b.y,a.z-b.z); public static Vector3 operator-(Vector3 a)=>new(-a.x,-a.y,-a.z);
 public static Vector3 operator*(Vector3 a,float s)=>new(a.x*s,a.y*s,a.z*s); public static Vector3 operator*(float s,Vector3 a)=>a*s;
 public static implicit operator Vector3(Vector2 v)=>new(v.x,v.y,0);
 public float sqrMagnitude=>x*x+y*y+z*z; public float magnitude=>MathF.Sqrt(sqrMagnitude); public Vector3 normalized{get{var m=magnitude;return m>1e-5f?this*(1/m):default;}}
 public static float Dot(Vector3 a,Vector3 b)=>a.x*b.x+a.y*b.y+a.z*b.z; public static Vector3 Cross(Vector3 a,Vector3 b)=>new(a.y*b.z-a.z*b.y,a.z*b.x-a.x*b.z,a.x*b.y-a.y*b.x);
 public static Vector3 Scale(Vector3 a,Vector3 b)=>new(a.x*b.x,a.y*b.y,a.z*b.z);
 public static Vector3 ProjectOnPlane(Vector3 a,Vector3 n)=>a-n*(Dot(a,n)/n.sqrMagnitude);}
public struct Quaternion { public float x,y,z,w; public Quaternion(float a,float b,float c,float d){x=a;y=b;z=c;w=d;} public static Quaternion identity=>new(0,0,0,1);
 static Quaternion Ax(Vector3 a,float d){float h=d*MathF.PI/360;var s=MathF.Sin(h);return new(a.x*s,a.y*s,a.z*s,MathF.Cos(h));}
 public static Quaternion Euler(float x,float y,float z)=>Ax(new(0,1,0),y)*Ax(new(1,0,0),x)*Ax(new(0,0,1),z);
 public static Quaternion operator*(Quaternion a,Quaternion b)=>new(a.w*b.x+a.x*b.w+a.y*b.z-a.z*b.y,a.w*b.y+a.y*b.w+a.z*b.x-a.x*b.z,a.w*b.z+a.z*b.w+a.x*b.y-a.y*b.x,a.w*b.w-a.x*b.x-a.y*b.y-a.z*b.z);
 public static Vector3 operator*(Quaternion q,Vector3 v){var u=new Vector3(q.x,q.y,q.z);var t=2*Vector3.Cross(u,v);return v+q.w*t+Vector3.Cross(u,t);}
 public static Quaternion Inverse(Quaternion q)=>new(-q.x,-q.y,-q.z,q.w);
 public static Quaternion Slerp(Quaternion a,Quaternion b,float t){float d=a.x*b.x+a.y*b.y+a.z*b.z+a.w*b.w;if(d<0){b=new(-b.x,-b.y,-b.z,-b.w);d=-d;}float p,q;if(d>.9995f){p=1-t;q=t;}else{float o=MathF.Acos(d),s=MathF.Sin(o);p=MathF.Sin((1-t)*o)/s;q=MathF.Sin(t*o)/s;}var r=new Quaternion(a.x*p+b.x*q,a.y*p+b.y*q,a.z*p+b.z*q,a.w*p+b.w*q);float m=1/MathF.Sqrt(r.x*r.x+r.y*r.y+r.z*r.z+r.w*r.w);return new(r.x*m,r.y*m,r.z*m,r.w*m);}
 public static Quaternion LookRotation(Vector3 f)=>LookRotation(f,Vector3.up);
 public static Quaternion LookRotation(Vector3 f,Vector3 u){f=f.normalized;var r=Vector3.Cross(u,f).normalized;u=Vector3.Cross(f,r);float m00=r.x,m01=u.x,m02=f.x,m10=r.y,m11=u.y,m12=f.y,m20=r.z,m21=u.z,m22=f.z,t=m00+m11+m22,s;
  if(t>0){s=MathF.Sqrt(t+1)*2;return new((m21-m12)/s,(m02-m20)/s,(m10-m01)/s,s/4);} if(m00>m11&&m00>m22){s=MathF.Sqrt(1+m00-m11-m22)*2;return new(s/4,(m01+m10)/s,(m02+m20)/s,(m21-m12)/s);} if(m11>m22){s=MathF.Sqrt(1+m11-m00-m22)*2;return new((m01+m10)/s,s/4,(m12+m21)/s,(m02-m20)/s);} s=MathF.Sqrt(1+m22-m00-m11)*2;return new((m02+m20)/s,(m12+m21)/s,s/4,(m10-m01)/s);}
}
public static class Mathf { public const float PI=MathF.PI,Deg2Rad=PI/180,Rad2Deg=180/PI; public static float Cos(float a)=>MathF.Cos(a); public static float Sin(float a)=>MathF.Sin(a); 
 public static float Tan(float a)=>MathF.Tan(a); public static float Asin(float a)=>MathF.Asin(a); public static float Atan2(float a,float b)=>MathF.Atan2(a,b); public static float Abs(float a)=>MathF.Abs(a); public static float Sign(float a)=>a>=0?1:-1; public static float Sqrt(float a)=>MathF.Sqrt(a);
 public static float Min(float a,float b)=>MathF.Min(a,b); public static float Max(float a,float b)=>MathF.Max(a,b); public static int Min(int a,int b)=>Math.Min(a,b); public static int Max(int a,int b)=>Math.Max(a,b); public static int CeilToInt(float a)=>(int)MathF.Ceiling(a);
 public static float Lerp(float a,float b,float t)=>a+(b-a)*Clamp01(t); public static float Exp(float a)=>MathF.Exp(a); public static float Pow(float a,float b)=>MathF.Pow(a,b); public static float Clamp(float a,float b,float c)=>Math.Clamp(a,b,c); public static float Clamp01(float a)=>Math.Clamp(a,0,1);}
public struct Pose { public Vector3 position; public Quaternion rotation; public Pose(Vector3 a,Quaternion b){position=a;rotation=b;} }
public class Material { public int id; }
public class Mesh { public string name; public Rendering.IndexFormat indexFormat; public int subMeshCount; public Vector3[] v,n; public Vector2[] uv; public List<int[]> t=new();
 public void SetVertices(List<Vector3> a)=>v=a.ToArray(); public void SetNormals(List<Vector3> a)=>n=a.ToArray(); public void SetUVs(int i,List<Vector2> a)=>uv=a.ToArray(); public void SetTriangles(List<int> a,int s,bool b)=>t.Add(a.ToArray()); public void RecalculateBounds(){} }
}
namespace Heliopause {
enum ClawFit { Original, Basic, Upgraded }
static class MoverRig { internal static readonly UnityEngine.Vector3 Fore=new(0,.034f,.176f); internal static readonly UnityEngine.Quaternion Hold=UnityEngine.Quaternion.Euler(0,72,0); }
public sealed partial class HeldTools { const int Rubber=0,Alloy=1,Pale=2,AmberSeal=3,Steel=4,Glass=5,Blue=6,Lens=7,Laminate=8,Shine=9,FoamBlue=16;
 sealed partial class Casting : FreightCasting { static readonly UnityEngine.Quaternion Vertical=UnityEngine.Quaternion.Euler(-90,0,0); }
 internal static UnityEngine.Mesh Make(string tool,UnityEngine.Material[] m,out UnityEngine.Material[] used){ var c=new Casting(); if(tool!="box" && tool!="canister") c.Grip(); c.Cast(tool); return c.Finish("x",m,out used); }
 sealed partial class Casting { internal void Grip(){Body(Rubber,new(0,0,0),34,43,112,14,4,Vertical);Body(Alloy,new(0,-56,0),37,47,7,13,2,Vertical);Body(Alloy,new(0,55,0),40,50,12,15,3,Vertical);Body(AmberSeal,new(0,60,0),39,49,3,14,1,Vertical);} internal void Cast(string tool){ if(tool.StartsWith("claw")){vertices.Clear();normals.Clear();batch.Clear();foreach(var f in faces)f.Clear();var w=tool.Split('+');bool On(string x)=>System.Array.IndexOf(w,x)>0;if(On("open")){ShellBody(On("finned"));Seams(Seam);}else ClawFigure(System.Enum.Parse<ClawMode>(w[1]),On("finned")?ClawFit.Upgraded:On("basic")?ClawFit.Basic:ClawFit.Original);Soil();if(On("hose"))Hose(110,new(150,-60,-230),new(120,-330,-420),70,4,18);return;} switch(tool){ case "builder": Driver(); break; case "hose": Mover(); break; case "monocular": Scope(); break; case "scanner": Receiver(); break; case "foam": Sprayer(); break; case "lamp": Lantern(); break; case "air": Flask(); break; case "kit": Bundle(); break; case "box": OreCrate(); break; case "canister": Canister(); break; case "refill": Refill(); break; case "upgrade": ClawUpgrade(); break; default: throw new System.ArgumentException(tool); } } } }
}
