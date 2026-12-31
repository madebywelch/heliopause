using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using Object=UnityEngine.Object;

namespace Heliopause
{
    public sealed partial class FaunaField
    {
        LifeFrost frost;
        // Rime has no herds, so this comes before the gate that asks for them.
        void Rim(bool draw)
        {
            if(OceanWorld.World==LifeLake.Home && !game.InOrbit && !game.Route.Active && !game.Lost && game.OverGround<LifeFrost.Horizon)
            {
                (frost??=new LifeFrost(game,models)).Show(draw);
            }
            else if(frost!=null)
            {
                frost.Dispose();
                frost=null;
            }
        }
    }

    // What shows of a lake from above: the crack at each end, and Hoarbloom round
    // every mouth in it. The breath that comes out freezes to the edge. Near -15
    // degrees it grows flat ferns and stars, in deep cold long needles, so the
    // frost tells how cold it is.
    internal sealed partial class LifeFrost : IDisposable
    {
        const float Seen=700;
        const float Far=170;                 // to the last rosette
        const int Rosettes=600, Forms=3, Parts=60;

        // Rosettes round one mouth, in metres east, up and north of it.
        sealed class Collar
        {
            internal LifeLake.Mouth mouth;
            internal Redwick[] wicks;
            internal int felt;
            internal int count;
            internal readonly Vector3[] at=new Vector3[Rosettes];
            internal readonly Quaternion[] pose=new Quaternion[Rosettes];
            internal readonly float[] size=new float[Rosettes], pick=new float[Rosettes];
            // The first forms are ferns, the others needles.
            internal readonly Matrix4x4[][] stand=new Matrix4x4[2*Forms][];
            internal readonly int[] shown=new int[2*Forms];
            internal float cold=float.NaN, share=-1;
            internal int ground, frame=-1;
        }

        // One end of a lake. Its mesh is laid a few steps at a time.
        sealed class Crack
        {
            internal LifeLake lake;
            internal bool set;
            internal float angle, to;
            internal int ground=-1;
            internal bool laying;
            internal Mesh mesh;
            internal double east,north;      // of the first point
            internal float height;
            internal readonly List<Vector3> points=new(), normals=new();
            internal readonly List<int> dark=new(), lips=new();
            internal bool joined;
        }

        readonly Expedition game;
        readonly Dictionary<uint,Collar> collars=new();
        readonly List<Crack> cracks=new();
        readonly List<LifeLake> lakes=new();
        readonly List<uint> gone=new();
        readonly Mesh[] forms=new Mesh[2*Forms];
        readonly Material crystal,ice,rim,pool;
        readonly Mesh water;
        Vector3 place;
        Quaternion turn;
        double east,north,seenEast=double.NaN,seenNorth;
        float height;
        int frame;

        readonly FaunaModels models;

        internal LifeFrost(Expedition game,FaunaModels models)
        {
            this.game=game;
            this.models=models;
            for(int i=0;i<Forms;i++) { forms[i]=Fern(i); forms[Forms+i]=Needles(i); }
            crystal=TrikeHose.Finish("Hoarbloom",new Color(.90f,.95f,1),0,.40f);
            crystal.enableInstancing=true;
            ice=TrikeHose.Finish("Black ice",new Color(.012f,.035f,.055f),0,.86f);
            pool=TrikeHose.Finish("Bell water",new Color(.045f,.23f,.28f),0,.89f);
            pool.EnableKeyword("_ENVIRONMENTREFLECTIONS_OFF");
            water=Pool();
            rim=TrikeHose.Finish("Lip of a crack",new Color(.84f,.88f,.92f),0,.25f);
        }

        // The live ground, or the same triangles where no tile is loaded yet. Where
        // somebody has dug or a ship has struck there is nothing to grow on.
        static bool Ground(double x,double z,out float y)
        {
            float whole=LifeLake.Floor(x,z);
            if(!OceanWorld.TryFloor(x,z,out y)) y=whole;
            return Abs(y-whole)<.18f;
        }
        static int Revision => GroundLedger.Count*7919+ImpactField.Version;

        internal void Show(bool draw)
        {
            east=game.Latitude*OceanWorld.Radius;
            north=game.SurfaceAngle*OceanWorld.Radius;
            height=game.Local.Position.y;
            var inverse=Quaternion.Inverse(game.Rotation);
            var here=new Vector3((float)(east-seenEast),height-place.y,(float)(north-seenNorth));
            // A parked ship keeps every matrix as it is.
            if(!(here.sqrMagnitude<1e-8f) || inverse!=turn)
            {
                frame++;
                (seenEast,seenNorth,place.y,turn)=(east,north,height,inverse);
            }
            var eye=game.eyes.transform.position;
            var level=game.Rotation*eye;
            double x=east+level.x,z=north+level.z;
            LifeLake.Around(x,z,Horizon+500,lakes);
            Stacks(eye,draw);
            if(Time.unscaledTime>expires) additions.Clear();
            if(!draw) return;
            targets.Clear();
            LifeLake.Around(x,z,Seen+500,lakes);
            NightFog();
            Trace(eye);
            models.Look(game.eyes);
            workers=0;
            bool below=false;
            foreach(var lake in lakes)
                foreach(var m in lake.Mouths)
                {
                    if(m.Tower) continue;
                    // From the room itself, or straight down through the mouth.
                    var root=Root(m.East,m.North,m.Height);
                    var from=Quaternion.Inverse(turn)*(eye-root);
                    if(from.y>2.5f || from.y<-9 || from.x*from.x+from.z*from.z>7*7) continue;
                    Hemline(lake,m,lake.Tide(BinarySystem.Time),root,eye);
                    below=true;
                }
            if(!below) rasp?.Quiet();
            Bloom(eye);
            if(workers>0) models.Flush();
        }

        Vector3 Root(double e,double n,float y) =>
            turn*new Vector3((float)(e-east),y-height,(float)ImpactField.Wrap(LifeLake.Home,n-north));

        // --- The crack ---------------------------------------------------------

        void Trace(Vector3 eye)
        {
            for(int i=cracks.Count-1;i>=0;i--)
                if(!lakes.Contains(cracks[i].lake))
                {
                    if(cracks[i].mesh) Object.Destroy(cracks[i].mesh);
                    cracks.RemoveAt(i);
                }
            foreach(var lake in lakes)
                for(int end=0;end<2;end++)
                {
                    bool set=end==1,known=false;
                    foreach(var c in cracks) known|=c.lake==lake && c.set==set;
                    if(!known) cracks.Add(new Crack { lake=lake,set=set });
                }
            int budget=Parts;
            foreach(var c in cracks)
            {
                var way=(c.set?.5f:-.5f)*c.lake.Width*c.lake.Way;
                var middle=Root(c.lake.East+way.x,c.lake.North+way.y,c.lake.Water);
                if((middle-eye).magnitude>Seen+.45f*c.lake.Width) continue;
                foreach(var m in c.lake.Mouths)
                {
                    if(m.Set!=c.set || m.Tower) continue;
                    var lip=Root(m.East,m.North,m.Height);
                    if((lip-eye).sqrMagnitude>96*96) continue;
                    var level=Root(m.East,m.North,c.lake.PoolLevel(m,BinarySystem.Time));
                    var surface=new RenderParams(pool) { shadowCastingMode=ShadowCastingMode.Off,layer=Sightlines.Landscape };
                    Graphics.RenderMesh(surface,water,0,Matrix4x4.TRS(level,turn,Vector3.one));
                }
                if(!c.laying && c.ground!=Revision) Begin(c);
                if(c.laying) Lay(c,ref budget);
                if(!c.mesh) continue;
                var at=Matrix4x4.TRS(Root(c.east,c.north,c.height),turn,Vector3.one);
                var look=new RenderParams(ice) { shadowCastingMode=ShadowCastingMode.Off, receiveShadows=true, layer=Sightlines.Landscape };
                Graphics.RenderMesh(look,c.mesh,0,at);
                look.material=rim;
                Graphics.RenderMesh(look,c.mesh,1,at);
            }
        }

        static void Begin(Crack c)
        {
            (c.angle,c.to)=c.lake.Reach(c.set);
            c.ground=Revision;
            c.laying=true;
            c.joined=false;
            c.points.Clear();
            c.normals.Clear();
            c.dark.Clear();
            c.lips.Clear();
            var p=c.lake.Crack(c.set,c.angle);
            (c.east,c.north)=(c.lake.East+p.x,c.lake.North+p.y);
            c.height=LifeLake.Floor(c.east,c.north);
        }

        static Mesh Pool()
        {
            const int sides=48;
            var points=new Vector3[sides+1];
            var faces=new int[sides*3];
            for(int i=0;i<sides;i++)
            {
                float a=i*2*PI/sides;
                points[i+1]=(RimePit.Radius+.3f)*new Vector3(Cos(a),0,Sin(a));
                faces[3*i+1]=1+(i+1)%sides;
                faces[3*i+2]=1+i;
            }
            var mesh=new Mesh { name="Bell water",vertices=points,triangles=faces };
            mesh.RecalculateNormals();
            return mesh;
        }

        // Metres along the crack to the closest mouth.
        static float Aside(Crack c,float angle,float radius)
        {
            float least=float.PositiveInfinity;
            foreach(float a in c.lake.Angles(c.set)) least=Min(least,Abs(a-angle)*radius);
            return least;
        }

        static void Lay(Crack c,ref int budget)
        {
            float radius=.5f*c.lake.Width-4;
            var (from,to)=c.lake.Reach(c.set);
            for(;budget>0 && c.angle<=to;budget--)
            {
                float a=c.angle,near=Aside(c,a,radius);
                c.angle+=(near<1.8f?.14f:near<4?.35f:.8f)/radius;
                var p=c.lake.Crack(c.set,a);
                var way=(c.lake.Crack(c.set,a+.2f/radius)-c.lake.Crack(c.set,a-.2f/radius)).normalized;
                var side=new Vector2(-way.y,way.x);
                double e=c.lake.East+p.x,n=c.lake.North+p.y;
                // A hair at its tips, a hand's breadth between the mouths and wide open at them.
                float tip=Clamp01(Min(a-from,to-a)*radius/12),t=near/(.5f*LifeLake.Long);
                float s=(a-from)*radius/1.7f;
                int knot=FloorToInt(s);
                float Rag(int i) => OceanWorld.Hash(unchecked(c.lake.Seed+(uint)(i*37+(c.set?5:0))));
                float ragged=SmoothStep(Rag(knot),Rag(knot+1),s-knot);
                float half=Max(tip*(.045f+.07f*ragged),t<1?.5f*LifeLake.Broad*Sqrt(1-t*t)*(.92f+.16f*ragged):0),lip=.05f+.12f*tip*(.5f+ragged);
                // The painted strip may be built before the terrain arrives.
                // Keep it off the shaft even then.
                bool shaft=false;
                if(near<1.3f)
                    foreach(var m in c.lake.Mouths)
                        if(m.Set==c.set && !m.Tower && Abs((float)(e-m.East))<2 &&
                            Abs((float)ImpactField.Wrap(LifeLake.Home,n-m.North))<2) { shaft=true; break; }
                if(shaft || !Ground(e,n,out _)) { c.joined=false; continue; }
                Vector3 Point(float across,float up)
                {
                    double x=e+side.x*across,z=n+side.y*across;
                    if(!Ground(x,z,out float y)) y=LifeLake.Floor(x,z);
                    return new Vector3((float)(x-c.east),y+up-c.height,(float)(z-c.north));
                }
                int first=c.points.Count;
                float ridge=.02f+.05f*tip*(.4f+ragged);
                Vector3 left=Point(-half,.018f),right=Point(half,.018f);
                var crest=Vector3.up*(ridge+.01f);
                // Two for the ice, then three for the lip on either side.
                c.points.Add(left); c.points.Add(right);
                c.points.Add(left); c.points.Add(left+crest); c.points.Add(Point(-half-lip,-.02f));
                c.points.Add(right); c.points.Add(right+crest); c.points.Add(Point(half+lip,-.02f));
                var outward=new Vector3(side.x,0,side.y);
                var up=Vector3.up;
                c.normals.Add(up); c.normals.Add(up);
                c.normals.Add((outward+up).normalized); c.normals.Add(up); c.normals.Add((up-.4f*outward).normalized);
                c.normals.Add((up-outward).normalized); c.normals.Add(up); c.normals.Add((up+.4f*outward).normalized);
                if(c.joined)
                {
                    // Left is behind the way, so this order faces the sky.
                    void Strip(List<int> into,int l,int r)
                    {
                        int b=first-8;
                        into.Add(b+l); into.Add(b+r); into.Add(first+r);
                        into.Add(first+r); into.Add(first+l); into.Add(b+l);
                    }
                    Strip(c.dark,0,1);
                    Strip(c.lips,4,3);
                    Strip(c.lips,3,2);
                    Strip(c.lips,5,6);
                    Strip(c.lips,6,7);
                }
                c.joined=true;
            }
            if(c.angle<=to) return;
            c.laying=false;
            if(!c.mesh) c.mesh=new Mesh { name="Crack over a lake",indexFormat=IndexFormat.UInt32 };
            c.mesh.Clear();
            c.mesh.SetVertices(c.points);
            c.mesh.SetNormals(c.normals);
            c.mesh.subMeshCount=2;
            c.mesh.SetTriangles(c.dark,0);
            c.mesh.SetTriangles(c.lips,1);
            c.mesh.RecalculateBounds();
        }

        // --- The frost ---------------------------------------------------------

        void Bloom(Vector3 eye)
        {
            foreach(var (key,c) in collars)
                if((Root(c.mouth.East,c.mouth.North,c.mouth.Height)-eye).sqrMagnitude>(Far+30)*(Far+30)) gone.Add(key);
            foreach(uint key in gone) collars.Remove(key);
            gone.Clear();
            bool grown=false;
            foreach(var lake in lakes)
                foreach(var m in lake.Mouths)
                {
                    var root=Root(m.East,m.North,m.Height);
                    float distance=(root-eye).magnitude;
                    if(distance>Far) continue;
                    if(!collars.TryGetValue(m.Seed,out var c) || c.ground!=Revision)
                    {
                        // One mouth a frame is quick enough for anybody on foot or in flight.
                        if(!grown) { grown=true; collars[m.Seed]=c=Grow(m); }
                        else if(c==null) continue;
                    }
                    Draw(c,root,distance);
                    if(m.Tower && distance<55 && c.count>0) Mend(lake,m,root,distance);
                    if(!m.Tower && c.count>0)
                    {
                        MouthFog(lake,m,root,distance);
                        if(distance<38) Wicks(c,lake.Tide(BinarySystem.Time),root,distance);
                    }
                }
        }

        static Collar Grow(in LifeLake.Mouth mouth)
        {
            var c=new Collar { mouth=mouth,ground=Revision };
            uint seed=mouth.Seed;
            float U(int k) => OceanWorld.Hash(unchecked(seed+0x9e3779b9u*(uint)k));
            if(Homes.Inside(LifeLake.Home,mouth.East,mouth.North,2.5f)>0) return c;
            // The draught leaves two to four gaps, and the collar is 40 to 60 cm wide.
            int gaps=2+(int)(2.999f*U(1));
            var across=new Vector2(-mouth.Along.y,mouth.Along.x);
            for(int i=0;i<Rosettes;i++)
            {
                int k=40+i*12;
                float a=2*PI*U(k),bare=0;
                for(int g=0;g<gaps;g++)
                {
                    float off=Abs(DeltaAngle(a*Rad2Deg,360*U(2+g))),half=9+15*U(8+g);
                    bare=Max(bare,1-Clamp01((off-half)/7));
                }
                if(U(k+1)<bare) continue;
                // Densest at the edge, a few stragglers out to a metre and a half.
                float wide=.40f+.20f*(.5f+.5f*Sin(3*a+6*U(14))),u=U(k+2);
                float d=U(k+3)<.86f?wide*u*Sqrt(u):wide+(1.5f-wide)*u*u;
                float x=Cos(a),y=Sin(a);
                // Out along the normal of the ellipse.
                var n=new Vector2(x/(.5f*LifeLake.Long),y/(.5f*LifeLake.Broad)).normalized;
                var at=(.5f*LifeLake.Long*x+n.x*(d-.03f))*mouth.Along+(.5f*LifeLake.Broad*y+n.y*(d-.03f))*across;
                if(!Ground(mouth.East+at.x,mouth.North+at.y,out float floor)) continue;
                var outward=(n.x*mouth.Along+n.y*across).normalized;
                int j=c.count++;
                c.at[j]=new Vector3(at.x,floor-mouth.Height,at.y);
                c.size[j]=(.45f+.55f*U(k+4))*Lerp(1,.4f,Clamp01(d/1.1f));
                c.pick[j]=U(k+5);
                // They lean away from the opening, the way the breath goes.
                c.pose[j]=Quaternion.AngleAxis(4+24*U(k+6),new Vector3(outward.y,0,-outward.x))*Quaternion.Euler(0,360*U(k+7),0);
            }
            for(int f=0;f<2*Forms;f++) c.stand[f]=new Matrix4x4[Rosettes];
            return c;
        }

        void Draw(Collar c,Vector3 root,float distance)
        {
            if(c.count==0) return;
            // Far ones are thinner. Their order is that of the seed, so any part of them is a whole ring.
            float share=Ceil(6*Lerp(1,.25f,InverseLerp(22,120,distance)))/6;
            ref readonly var m=ref c.mouth;
            float cold=WorldClimate.Celsius(LifeLake.Home,m.East/OceanWorld.Radius,m.North/OceanWorld.Radius,m.Height,m.Height,BinarySystem.Time);
            if(c.frame!=frame || share!=c.share || !(Abs(cold-c.cold)<.5f))
            {
                (c.frame,c.share,c.cold)=(frame,share,cold);
                Array.Clear(c.shown,0,c.shown.Length);
                // Ferns alone down to -20, needles alone from -44.
                float needles=InverseLerp(-20,-44,cold);
                float fern=.20f,needle=Lerp(.16f,.40f,InverseLerp(-26,-58,cold));
                int count=(int)(share*c.count);
                for(int i=0;i<count;i++)
                {
                    bool sharp=c.pick[i]<needles;
                    int f=i%Forms+(sharp?Forms:0);
                    c.stand[f][c.shown[f]++]=Matrix4x4.TRS(root+turn*c.at[i],turn*c.pose[i],Vector3.one*(c.size[i]*(sharp?needle:fern)));
                }
            }
            var look=new RenderParams(crystal) { shadowCastingMode=distance<25?ShadowCastingMode.On:ShadowCastingMode.Off, receiveShadows=true,
                layer=Sightlines.Landscape, worldBounds=new Bounds(root,Vector3.one*7) };
            for(int f=0;f<2*Forms;f++) if(c.shown[f]>0) Graphics.RenderMeshInstanced(look,forms[f],0,c.stand[f],c.shown[f]);
        }

        // Thirteen flat blades with side blades at sixty degrees, as wide as they are long.
        static Mesh Fern(int id)
        {
            var points=new List<Vector3>();
            var normals=new List<Vector3>();
            var faces=new List<int>();
            for(int i=0;i<13;i++)
            {
                float U(int k) => Rubble.Chance(LifeLake.Home,8100+id,i*8+k);
                float yaw=2*PI*(i+.7f*U(0))/13,lift=Lerp(.18f,1.25f,U(1)),length=.55f+.45f*U(2);
                var way=new Vector3(Cos(yaw)*Cos(lift),Sin(lift),Sin(yaw)*Cos(lift));
                var flat=new Vector3(-Sin(yaw),0,Cos(yaw));
                var up=Vector3.Cross(flat,way).normalized;
                if(up.y<0) up=-up;
                Leaf(points,normals,faces,Vector3.zero,way,flat,up,length,.028f);
                for(int k=1;k<=3;k++)
                    for(int s=-1;s<=1;s+=2)
                        Leaf(points,normals,faces,way*(length*(.14f+.2f*k)),.5f*way+.866f*s*flat,.866f*way-.5f*s*flat,up,length*(.40f-.09f*k),.024f);
            }
            return Build("Fern frost",points,normals,faces);
        }

        // One narrow kite, seen from both sides.
        static void Leaf(List<Vector3> points,List<Vector3> normals,List<int> faces,Vector3 root,Vector3 way,Vector3 flat,Vector3 up,float length,float half)
        {
            for(int side=0;side<2;side++)
            {
                int n=points.Count;
                points.Add(root); points.Add(root+way*(.4f*length)-flat*half); points.Add(root+way*length); points.Add(root+way*(.4f*length)+flat*half);
                var normal=side==0?up:-up;
                for(int k=0;k<4;k++) normals.Add(normal);
                Face(points,faces,normal,n,n+1,n+2);
                Face(points,faces,normal,n,n+2,n+3);
            }
        }
        static void Face(List<Vector3> points,List<int> faces,Vector3 normal,int a,int b,int c)
        {
            if(Vector3.Dot(Vector3.Cross(points[b]-points[a],points[c]-points[a]),normal)<0) (b,c)=(c,b);
            faces.Add(a); faces.Add(b); faces.Add(c);
        }

        // Thirteen slim columns, three-sided, close to upright.
        static Mesh Needles(int id)
        {
            var points=new List<Vector3>();
            var normals=new List<Vector3>();
            var faces=new List<int>();
            for(int i=0;i<13;i++)
            {
                float U(int k) => Rubble.Chance(LifeLake.Home,8200+id,i*8+k);
                float yaw=2*PI*(i+U(0))/13,lean=.08f+.6f*U(1)*U(1),length=.4f+.6f*U(2),half=.010f+.012f*U(3),spin=2*PI*U(4);
                var way=new Vector3(Cos(yaw)*Sin(lean),Cos(lean),Sin(yaw)*Sin(lean));
                var root=new Vector3(Cos(yaw),0,Sin(yaw))*(.10f*U(5));
                var u=Vector3.Cross(way,Vector3.right).normalized;
                var v=Vector3.Cross(way,u);
                Vector3 Corner(int k) => Cos(spin+k*2*PI/3)*u+Sin(spin+k*2*PI/3)*v;
                for(int k=0;k<3;k++)
                {
                    int n=points.Count;
                    var normal=(Corner(k)+Corner(k+1)).normalized;
                    points.Add(root+half*Corner(k)); points.Add(root+half*Corner(k+1)); points.Add(root+way*length);
                    for(int j=0;j<3;j++) normals.Add(normal);
                    Face(points,faces,normal,n,n+1,n+2);
                }
            }
            return Build("Needle frost",points,normals,faces);
        }

        // Thin ice lets the light through, so a blade is lit much like the snow under it
        // from either side. Its faces only shade it a little.
        static Mesh Build(string name,List<Vector3> points,List<Vector3> normals,List<int> faces)
        {
            for(int i=0;i<normals.Count;i++) normals[i]=(Vector3.up+.5f*normals[i]).normalized;
            var mesh=new Mesh { name=name };
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetTriangles(faces,0);
            return mesh;
        }

        public void Dispose()
        {
            fog.Dispose();
            wickForms?.Dispose();
            rasp?.Dispose();
            if(slap) Object.Destroy(slap.gameObject);
            DisposeStacks();
            Object.Destroy(slush);
            Object.Destroy(rust);
            foreach(var c in cracks) if(c.mesh) Object.Destroy(c.mesh);
            foreach(var mesh in forms) Object.Destroy(mesh);
            Object.Destroy(crystal);
            Object.Destroy(ice);
            Object.Destroy(rim);
            Object.Destroy(pool);
            Object.Destroy(water);
        }
    }
}
