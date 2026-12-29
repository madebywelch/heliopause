using System;
using System.Collections.Generic;
using UnityEngine;
using Unity.Scripting.LifecycleManagement;
using Object=UnityEngine.Object;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // Rime's frozen surface spans the water. A hull presses an opening through
    // it. The ground journal carries the cut, never a dent in the bed below.
    [AutoStaticsCleanup]
    internal sealed partial class PackIce : IDisposable
    {
        internal const int Rime=3;
        const float Thickness=.18f, Edge=1.1f;
        [NoAutoStaticsCleanup] static readonly List<GroundStroke> cuts=new();
        static int revision;
        internal static void Clear() { cuts.Clear(); revision++; }
        internal static void Apply(in GroundStroke cut) { cuts.Add(cut); revision++; }

        // A separate operation in the host log. It cannot be requested by a
        // peer as a ground stroke, or replace an existing crater.
        internal static bool Valid(in GroundStroke cut) =>
            cut.world==Rime && cut.op==GroundStroke.Op.Fracture && Abs(cut.depth-Thickness)<.001f &&
            cut.radius is >=1 and <=12 && cut.length<=40 && cut.swell==0 && cut.reach==0 && cut.enter==1 &&
            Place.Valid(Rime,cut.east,cut.north,40) && Math.Abs(cut.north)<=Math.PI*OceanWorld.RadiusOf(Rime)+.01;

        // The outboard shoes of the hauler and the driller reach through
        // the surface even retracted. Project those too, including on heel.
        static void Outline(ShipType hull,Quaternion pose,out Vector2 tip,out float radius)
        {
            var beam=hull.Waterplane.x;
            float span=(hull.Waterplane.y-beam*.7f)*.5f;
            var f=pose*Vector3.forward;
            tip=span*new Vector2(f.x,f.z);
            radius=.58f*beam+1.15f;
            float length=Max(.001f,tip.sqrMagnitude);
            float rim=Max(hull.Shoe.Half.x,hull.Shoe.Half.y)+.88f;
            foreach(var leg in hull.Legs)
            {
                var foot=pose*leg.Sole;
                var p=new Vector2(foot.x,foot.z);
                var side=p-tip*Clamp(Vector2.Dot(p,tip)/length,-1,1);
                radius=Max(radius,side.magnitude+rim);
            }
        }

        // A current can carry a vessel along a broken lead. It cannot
        // drive one through an unbroken sheet. The jets still can.
        internal static bool Braced(ShipType hull,double x,double z,Quaternion pose,Vector3 drift)
        {
            Outline(hull,pose,out var tip,out float radius);
            var direction=new Vector2(drift.x,drift.z).normalized;
            var rim=Sign(Vector2.Dot(direction,tip))*tip+direction*(radius+.5f);
            for(int i=cuts.Count-1;i>=0;i--)
                if(cuts[i].Near(x+rim.x,z+rim.y,0)) return false;
            return true;
        }

        // The rounded ends of the opening run along the waterplane. A drifting
        // vessel has to reach fresh ice before it leaves another mark.
        internal static bool Break(ShipType hull,double x,double z,Quaternion pose)
        {
            Outline(hull,pose,out var tip,out float radius);
            for(int i=cuts.Count-1;i>=0;i--)
            {
                var cut=cuts[i];
                const float allowance=.48f;
                if(cut.radius+allowance>=radius && cut.Near(x+tip.x,z+tip.y,allowance-radius) &&
                    cut.Near(x-tip.x,z-tip.y,allowance-radius)) return false;
            }
            if(GroundLog.Full || OceanWorld.TryLand(Rime,x,z,out _,out _)) return false;
            if(GroundLog.Guest) return true;
            var stroke=new GroundStroke(GroundStroke.Op.Fracture,Rime,x+tip.x,z+tip.y,Thickness,radius,tip.normalized,tip.magnitude*2);
            if(!Valid(stroke)) return false;
            GroundLog.Take(new GroundRecord(Rime,0,stroke));
            return true;
        }

        // A broken edge costs work in proportion to its width. Subtract work
        // from the downward kinetic energy without reversing the velocity.
        internal static void Strike(ShipType hull,double x,double z,Quaternion pose,float mass,ref Vector3 velocity)
        {
            if(OceanWorld.World!=Rime || !Break(hull,x,z,pose)) return;
            const float workPerMetre=480;
            velocity.y=-Sqrt(Max(0,velocity.y*velocity.y-2*workPerMetre*hull.Waterplane.x/mass));
        }

        // One quarter-metre field, aligned to planet coordinates. The texture
        // and the walking mesh use the same openings at the same resolution.
        const int Side=1024, Half=40;
        const float Cell=.25f, Width=Side*Cell;
        static readonly int Map=Shader.PropertyToID("_PackIce"), Frame=Shader.PropertyToID("_PackFrame");
        byte[] field;
        Texture2D picture;
        MeshCollider floor;
        Mesh mesh;
        List<Vector3> vertices;
        List<int> triangles;
        int read=-1, painted, floorX, floorZ, count, scars;
        double east,north;
        bool active, fitted;

        void Paint(in GroundStroke cut)
        {
            float x=(float)(cut.east-east), z=(float)ImpactField.Wrap(Rime,cut.north-north);
            float extent=cut.length+cut.radius+Edge+.3f;
            if(x+extent<0 || x-extent>Width || z+extent<0 || z-extent>Width) return;
            int x0=Max(0,FloorToInt((x-extent)/Cell)), z0=Max(0,FloorToInt((z-extent)/Cell));
            int x1=Min(Side,CeilToInt((x+extent)/Cell)), z1=Min(Side,CeilToInt((z+extent)/Cell));
            for(int j=z0;j<z1;j++)
            for(int i=x0;i<x1;i++)
            {
                int at=i+j*Side;
                if(field[at]==255) continue;
                double u=east+(i+.5f)*Cell, v=north+(j+.5f)*Cell;
                var d=new Vector2((i+.5f)*Cell-x,(j+.5f)*Cell-z);
                float distance=(d+cut.axis*Clamp(-Vector2.Dot(d,cut.axis),0,cut.length)).magnitude;
                if(distance>cut.radius+Edge+.3f) continue;
                // Broken slabs at the edge agree even across a chart seam.
                float chip=OceanWorld.Hash(OceanWorld.SiteSeed(Rime,(int)Math.Floor(u*2),(int)Math.Floor(ImpactField.Wrap(Rime,v)*2)));
                float parted=cut.radius-distance+.53f*(chip-.5f);
                field[at]=(byte)Max(field[at],RoundToInt(255*Clamp01(.5f+parted/(2*Edge))));
            }
        }

        void Draw(double x,double z,bool moved)
        {
            if(!picture)
            {
                picture=new Texture2D(Side,Side,TextureFormat.R8,false,true){ name="Broken pack", wrapMode=TextureWrapMode.Clamp };
                field=new byte[Side*Side];
            }
            // Only repaint the history on moving the window or loading a save.
            if(moved || revision-read!=cuts.Count-painted)
            {
                east=Math.Floor(x/16)*16-Width*.5;
                north=Math.Floor(z/16)*16-Width*.5;
                Array.Clear(field,0,field.Length);
                painted=0;
            }
            while(painted<cuts.Count) Paint(cuts[painted++]);
            picture.SetPixelData(field,0);
            picture.Apply(false);
            Shader.SetGlobalTexture(Map,picture);
            read=revision;
        }

        internal bool Bears(double x,double z)
        {
            if(!active || OceanWorld.World!=Rime) return false;
            int i=(int)Math.Floor((x-east)/Cell), j=(int)Math.Floor(ImpactField.Wrap(Rime,z-north)/Cell);
            return (uint)i<Side && (uint)j<Side && field[i+j*Side]<128 &&
                (GroundLedger.Count==0 && ImpactField.Count==0 || !OceanWorld.DryPit(x,z));
        }

        internal void Follow(Expedition game)
        {
            if(!active && OceanWorld.World!=Rime) return;
            var frame=game.Stance;
            var eye=frame.turn*game.eyes.transform.position;
            if(OceanWorld.World!=Rime || game.InOrbit || game.Route.Active || frame.height+eye.y>210)
            {
                if(active)
                {
                    active=false;
                    fitted=false;
                    if(floor) floor.enabled=false;
                    Shader.SetGlobalVector(Frame,Vector4.zero);
                }
                return;
            }
            double x=frame.latitude*OceanWorld.Radius, z=frame.angle*OceanWorld.Radius;
            double a=x+eye.x,b=z+eye.z;
            bool moved=!active || Math.Abs(a-east-Width*.5)>32 || Math.Abs(b-north-Width*.5)>32;
            bool changed=moved || read!=revision;
            if(changed) Draw(a,b,moved);
            active=true;
            Shader.SetGlobalVector(Frame,new Vector4((float)(x-east),(float)(z-north),1/Width,Thickness));
            var feet=frame.turn*game.transform.position;
            if(!game.Outside || Abs(frame.height+feet.y)>16)
            {
                fitted=false;
                if(floor) floor.enabled=false;
                return;
            }
            int u=(int)Math.Floor((x+feet.x-east)/Cell),v=(int)Math.Floor((z+feet.z-north)/Cell);
            if(changed || !fitted || Abs(u-floorX)>Half/2 || Abs(v-floorZ)>Half/2 ||
                count!=GroundLedger.Count || scars!=ImpactField.Version)
                Build(u,v);
            var inverse=Quaternion.Inverse(frame.turn);
            floor.transform.SetPositionAndRotation(inverse*new Vector3((float)(east+floorX*Cell-x),-frame.height-OpenOcean.Draft,(float)(north+floorZ*Cell-z)),inverse);
            floor.enabled=floor.sharedMesh!=null;
        }

        // Span whole runs, with an underside so somebody who dived beneath
        // the sheet can come back up only through a real opening.
        void Build(int u,int v)
        {
            if(!floor)
            {
                floor=new GameObject("Pack ice"){layer=Sightlines.Sea}.AddComponent<MeshCollider>();
                mesh=new Mesh{name="Pack ice"};
                vertices=new(1024);
                triangles=new(2048);
            }
            fitted=true;
            floorX=u;
            floorZ=v;
            count=GroundLedger.Count;
            scars=ImpactField.Version;
            vertices.Clear();
            triangles.Clear();
            bool Solid(int i,int j) => Bears(east+(i+.5f)*Cell,north+(j+.5f)*Cell);
            void Face(Vector3 a,Vector3 b,Vector3 c,Vector3 d)
            {
                int n=vertices.Count;
                vertices.Add(a); vertices.Add(b); vertices.Add(c); vertices.Add(d);
                triangles.Add(n); triangles.Add(n+1); triangles.Add(n+2);
                triangles.Add(n+2); triangles.Add(n+3); triangles.Add(n);
            }
            var down=Vector3.down*Thickness;
            for(int j=v-Half;j<v+Half;j++)
            for(int i=u-Half;i<u+Half;)
            {
                if(!Solid(i,j)) { i++; continue; }
                int start=i++;
                while(i<u+Half && Solid(i,j)) i++;
                var a=new Vector3((start-u)*Cell,0,(j-v)*Cell);
                var b=a+Vector3.forward*Cell;
                var c=new Vector3((i-u)*Cell,0,b.z);
                var d=c-Vector3.forward*Cell;
                Face(a,b,c,d);
                Face(d+down,c+down,b+down,a+down);
                if(start>u-Half) Face(b,a,a+down,b+down);
                if(i<u+Half) Face(d,c,c+down,d+down);
                for(int n=start;n<i;n++)
                {
                    var low=a+Vector3.right*((n-start)*Cell);
                    var high=low+Vector3.forward*Cell;
                    var dx=Vector3.right*Cell;
                    if(!Solid(n,j-1)) Face(low,low+dx,low+dx+down,low+down);
                    if(!Solid(n,j+1)) Face(high+dx,high,high+down,high+dx+down);
                }
            }
            floor.sharedMesh=null;
            mesh.Clear();
            if(vertices.Count==0) return;
            mesh.SetVertices(vertices);
            mesh.SetTriangles(triangles,0);
            floor.sharedMesh=mesh;
        }

        public void Dispose()
        {
            if(active) Shader.SetGlobalVector(Frame,Vector4.zero);
            if(floor) Object.Destroy(floor.gameObject);
            if(mesh) Object.Destroy(mesh);
            if(picture)
            {
                Shader.SetGlobalTexture(Map,null);
                Object.Destroy(picture);
            }
        }
    }
}
