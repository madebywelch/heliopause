using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // What CabinSystems asks of the wet room of a ship.
    interface IWashroom
    {
        Vector3 ShowerHead { get; }
        int DeflectedJets { get; }
        float FlushProgress { get; }
        byte Preset { get; }
        float LoadKW { get; }
        void Test(Ray ray,bool live,ref string nearest,ref float range);
        bool Toggle(string circuit);
        bool? State(string circuit);
        string Describe(string circuit,FlightSettings chosen);
        void Stop();
        void Follow(bool shower,bool lidOpen,byte temperature,bool flushing,float dt);
        void Tick(float dt,bool flushing=false);
        void Dispose();
    }

    // The washroom of the hauler is a wet cell: toilet and sink stand in the shower.
    // Bowl and shower head have the shape of the Kestrel's, so they run with the
    // same water. What the spray reaches gets wet and dries again.
    // Places are those of TOILET, SINK and SHOWER in Tools/Blender/dray/plan.py.
    sealed class DrayWashroom : IWashroom
    {
        const float FlushSeconds=2.4f, Rise=.56f, Soak=7, Dry=80;
        const string Lid="Toilet lid";
        // The seat, the drain of the basin, and how far the water falls to it.
        internal static readonly Vector3 Seat=new(-.905f,1.875f,9.475f), Drain=new(-1.165f,2.135f,11.010f);
        internal const float Fall=.25f;
        // The head, and how much longer the water falls here than on the Kestrel.
        static readonly Vector3 head=new(-.76f,3.47f,10.25f);
        const float Stretch=(3.47f-1.408f)/(1.959f-.071f);
        static readonly int wetId=Shader.PropertyToID("_Wet"), roseId=Shader.PropertyToID("_Rose");
        static readonly Bounds shut=new(new(-.905f,1.896f,9.475f),new(.43f,.055f,.57f));

        readonly ShipRig rig;
        readonly Transform cab;
        readonly ShipPlan.Body lid;
        readonly Mesh pool, film;
        readonly Material water, damp;
        readonly MeshRenderer surface, walls;
        readonly WetRoom shower;
        readonly GameObject spray;
        bool raised;
        float travel, angle, flush, wet;

        internal DrayWashroom(ShipRig rig,Shader shader,Transform suit)
        {
            this.rig=rig;
            cab=rig.Body("Cab");
            lid=rig.Plan.Find(rig.Plan.bodies,b=>b.name==Lid,Lid);
            water=new Material(shader);
            water.SetVector("_Pool",new(WetRoom.CutterBowl.x,WetRoom.CutterBowl.z,1.33f,WetRoom.CutterBowl.y));
            var vertices=new List<Vector3>();
            var uv=new List<Vector4>();
            var faces=new List<int>();
            WetRoom.Bowl(vertices,uv,faces,true);
            pool=new Mesh{ name="Toilet water" };
            pool.SetVertices(vertices);
            pool.SetUVs(0,uv);
            pool.SetTriangles(faces,0);
            pool.RecalculateBounds();
            var at=new GameObject("Toilet water").transform;
            at.SetParent(cab,false);
            // The other bowl looks along +X, this one ahead.
            var turn=Quaternion.Euler(0,-90,0);
            at.SetLocalPositionAndRotation(new Vector3(Seat.x,1.43f+WetRoom.CutterBowl.y,Seat.z)-turn*WetRoom.CutterBowl,turn);
            at.gameObject.AddComponent<MeshFilter>().sharedMesh=pool;
            surface=at.gameObject.AddComponent<MeshRenderer>();
            surface.sharedMaterial=water;
            surface.shadowCastingMode=ShadowCastingMode.Off;
            surface.receiveShadows=false;
            surface.enabled=false;
            spray=new GameObject("Shower");
            spray.transform.SetParent(cab,false);
            spray.transform.localScale=new(1,Stretch,1);
            spray.transform.localPosition=head-Vector3.Scale(WetRoom.CutterRose,spray.transform.localScale);
            shower=new WetRoom(spray.transform,shader,suit);
            damp=new Material(Resources.Load<Shader>("WetWalls")){ name="Wet walls" };
            damp.SetVector(roseId,head);
            film=Walls();
            // The mirror has no picture of what lies behind water.
            at.gameObject.layer=WetMirror.Structure;
            var on=new GameObject("Wet walls"){ layer=WetMirror.Structure };
            on.transform.SetParent(cab,false);
            on.AddComponent<MeshFilter>().sharedMesh=film;
            walls=on.AddComponent<MeshRenderer>();
            walls.sharedMaterial=damp;
            walls.shadowCastingMode=ShadowCastingMode.Off;
            walls.receiveShadows=false;
            walls.enabled=false;
        }

        // A skin three millimetres before every wall, the floor and the pane. The
        // coordinates on it are metres, across and up. The third is 1 on the floor.
        static Mesh Walls()
        {
            var points=new List<Vector3>();
            var maps=new List<Vector3>();
            var faces=new List<int>();
            void Sheet(Vector3 low,Vector3 across,Vector3 up,bool floor=false)
            {
                // Fine enough for the spray to fade over it.
                int m=Mathf.Max(1,Mathf.CeilToInt(across.magnitude/.25f)), n=Mathf.Max(1,Mathf.CeilToInt(up.magnitude/.25f)), first=points.Count;
                var off=Vector3.Cross(up,across).normalized;
                if(Vector3.Dot(off,head-new Vector3(0,.9f,0)-low)<0) off=-off;
                float start=.37f*points.Count;
                for(int j=0;j<=n;j++)
                    for(int i=0;i<=m;i++)
                    {
                        points.Add(low+across*(i/(float)m)+up*(j/(float)n)+off*.003f);
                        maps.Add(new(start+across.magnitude*i/m,up.magnitude*j/n,floor ? 1 : 0));
                        if(i==m || j==n) continue;
                        int a=first+j*(m+1)+i;
                        faces.AddRange(new[]{ a,a+m+1,a+1, a+1,a+m+1,a+m+2 });
                    }
            }
            void Hull(float aft,float fore,float x0,float y0,float x1,float y1) => Sheet(new(x0,y0,aft),new(0,0,fore-aft),new(x1-x0,y1-y0,0));
            float Lean(float y) => Mathf.Lerp(-1.42f,-1.342f,(y-1.88f)/1.45f);
            Hull(9.06f,11.22f,-1.255f,1.41f,-1.42f,1.88f);
            Hull(9.06f,10.23f,-1.42f,1.88f,-1.342f,3.33f);
            Hull(10.85f,11.22f,-1.42f,1.88f,-1.342f,3.33f);
            Hull(10.23f,10.85f,-1.42f,1.88f,Lean(2.40f),2.40f);
            Hull(10.23f,10.85f,Lean(3.15f),3.15f,-1.342f,3.33f);
            // The pane, down in its reveal.
            Hull(10.29f,10.79f,Lean(2.52f)-.045f,2.52f,Lean(3.00f)-.045f,3.00f);
            Sheet(new(-1.34f,1.41f,11.225f),new(1.068f,0,0),new(0,1.92f,0));
            Sheet(new(-.272f,1.41f,9.70f),new(0,0,.70f),new(0,2.12f,0));
            Sheet(new(-.56f,1.41f,9.70f),new(.288f,0,0),new(0,2.12f,0));
            Sheet(new(-.56f,1.41f,9.05f),new(0,0,.65f),new(0,2.12f,0));
            Sheet(new(-1.24f,1.409f,9.72f),new(.96f,0,0),new(0,0,1.5f),true);
            var mesh=new Mesh{ name="Wet walls" };
            mesh.SetVertices(points);
            mesh.SetUVs(0,maps);
            mesh.SetTriangles(faces,0);
            mesh.RecalculateBounds();
            return mesh;
        }

        public void Dispose()
        {
            Object.Destroy(pool);
            Object.Destroy(water);
            Object.Destroy(film);
            Object.Destroy(damp);
            shower.Dispose();
            if(surface) Object.Destroy(surface.gameObject);
            if(walls) Object.Destroy(walls.gameObject);
            if(spray) Object.Destroy(spray);
        }

        public Vector3 ShowerHead => head;
        public int DeflectedJets => shower.DeflectedJets;
        public byte Preset => shower.Preset;
        public float FlushProgress => flush>0 ? 1-flush/FlushSeconds : 0;
        public float LoadKW => shower.LoadKW+(flush>0 ? .18f : 0);

        public void Test(Ray ray,bool live,ref string nearest,ref float range)
        {
            var back=Quaternion.AngleAxis(-angle,lid.axis);
            var start=lid.pivot+back*(cab.InverseTransformPoint(ray.origin)-lid.pivot);
            if(!shut.IntersectRay(new Ray(start,back*cab.InverseTransformDirection(ray.direction)),out float hit) || hit<0 || hit>=range) return;
            (nearest,range)=(Lid,hit);
        }

        public bool Toggle(string circuit)
        {
            switch(circuit)
            {
                case Lid: raised=!raised; return true;
                case "Flush": if(flush<=0) flush=FlushSeconds; return true;
                default: return shower.Toggle(circuit);
            }
        }

        public bool? State(string circuit) => circuit switch
        {
            Lid=>raised, "Flush"=>flush>0, _=>shower.State(circuit)
        };

        public string Describe(string circuit,FlightSettings chosen) => circuit switch
        {
            Lid=>raised ? "Close lid" : "Open lid", "Flush"=>flush>0 ? "Flushing" : "Flush", _=>shower.Describe(circuit,chosen)
        };

        public void Stop()
        {
            flush=0;
            shower.Stop();
        }

        public void Follow(bool running,bool lidOpen,byte temperature,bool flushing,float dt)
        {
            raised=lidOpen;
            if(!flushing) flush=0;
            else if(flush<=0) flush=FlushSeconds;
            shower.Follow(running,false,temperature,false,0);
            Tick(dt,flushing);
        }

        public void Tick(float dt,bool flushing=false)
        {
            shower.Tick(dt);
            bool running=shower.State("Shower")==true;
            wet=Mathf.MoveTowards(wet,running ? 1 : 0,dt/(running ? Soak : Dry));
            walls.enabled=wet>0;
            if(wet>0) damp.SetVector(wetId,new(wet,running ? 1 : 0));
            travel=Mathf.MoveTowards(travel,raised ? 1 : 0,dt/Rise);
            // A visitor holds the last pose until the captain ends the flush.
            flush=Mathf.Max(flushing ? .001f : 0,flush-dt);
            float next=lid.max*Mathf.SmoothStep(0,1,travel);
            if(next!=angle) rig.Turn(Lid,angle=next);
            surface.enabled=travel>0;
            if(surface.enabled) water.SetVector("_Cycle",new(0,1,FlushProgress,flush>0 ? 1 : 0));
        }
    }
}
