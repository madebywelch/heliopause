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

    // The washroom of a hull with a plan. Bowl and shower head have the shape of the
    // Kestrel's, so they run with the same water. The plan says where they stand. What
    // the spray reaches gets wet and dries again. Not every ship has a shower.
    sealed class Washroom : IWashroom
    {
        const float FlushSeconds=2.4f, Rise=.56f, Soak=7, Dry=80, Rim=.445f;
        const string Lid="Toilet lid";
        // How much longer the water falls here than on the Kestrel, whose floor lies at .071.
        const float Drop=1.959f-.071f;
        static readonly int wetId=Shader.PropertyToID("_Wet"), roseId=Shader.PropertyToID("_Rose");

        readonly ShipPlan.Wash place;
        readonly ShipRig rig;
        readonly Transform room;
        readonly ShipPlan.Body lid;
        readonly Mesh pool, film;
        readonly Material water, damp;
        readonly MeshRenderer surface, walls;
        readonly WetRoom shower;
        readonly GameObject spray;
        bool raised;
        float travel, angle, flush, wet;

        internal Washroom(ShipRig rig,ShipPlan.Wash place,Shader shader,Transform suit)
        {
            this.rig=rig;
            this.place=place;
            room=rig.Body(place.body);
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
            at.SetParent(room,false);
            // The other bowl looks along +X.
            var turn=Quaternion.Euler(0,place.yaw-90,0);
            at.SetLocalPositionAndRotation(place.seat+Vector3.up*(WetRoom.CutterBowl.y-Rim)-turn*WetRoom.CutterBowl,turn);
            at.gameObject.AddComponent<MeshFilter>().sharedMesh=pool;
            surface=at.gameObject.AddComponent<MeshRenderer>();
            surface.sharedMaterial=water;
            surface.shadowCastingMode=ShadowCastingMode.Off;
            surface.receiveShadows=false;
            surface.enabled=false;
            // The mirror has no picture of what lies behind water.
            at.gameObject.layer=WetMirror.Structure;
            if(!place.Shower) return;
            spray=new GameObject("Shower");
            spray.transform.SetParent(room,false);
            spray.transform.localScale=new(1,(place.head.y-place.floor)/Drop,1);
            spray.transform.localPosition=place.head-Vector3.Scale(WetRoom.CutterRose,spray.transform.localScale);
            shower=new WetRoom(spray.transform,shader,suit);
            damp=new Material(Resources.Load<Shader>("WetWalls")){ name="Wet walls" };
            damp.SetVector(roseId,place.head);
            film=Walls(place);
            var on=new GameObject("Wet walls"){ layer=WetMirror.Structure };
            on.transform.SetParent(room,false);
            on.AddComponent<MeshFilter>().sharedMesh=film;
            walls=on.AddComponent<MeshRenderer>();
            walls.sharedMaterial=damp;
            walls.shadowCastingMode=ShadowCastingMode.Off;
            walls.receiveShadows=false;
            walls.enabled=false;
        }

        // A skin three millimetres before every wall, the floor and the pane. The
        // coordinates on it are metres, across and up. The third is 1 on the floor.
        static Mesh Walls(ShipPlan.Wash place)
        {
            var points=new List<Vector3>();
            var maps=new List<Vector3>();
            var faces=new List<int>();
            foreach(var sheet in place.sheets)
            {
                var (low,across,up)=(sheet.low,sheet.across,sheet.up);
                // Fine enough for the spray to fade over it.
                int m=Mathf.Max(1,Mathf.CeilToInt(across.magnitude/.25f)), n=Mathf.Max(1,Mathf.CeilToInt(up.magnitude/.25f)), first=points.Count;
                var off=Vector3.Cross(up,across).normalized;
                if(Vector3.Dot(off,place.head-new Vector3(0,.9f,0)-low)<0) off=-off;
                float start=.37f*points.Count;
                for(int j=0;j<=n;j++)
                    for(int i=0;i<=m;i++)
                    {
                        points.Add(low+across*(i/(float)m)+up*(j/(float)n)+off*.003f);
                        maps.Add(new(start+across.magnitude*i/m,up.magnitude*j/n,sheet.floor ? 1 : 0));
                        if(i==m || j==n) continue;
                        int a=first+j*(m+1)+i;
                        faces.AddRange(new[]{ a,a+m+1,a+1, a+1,a+m+1,a+m+2 });
                    }
            }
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
            shower?.Dispose();
            if(surface) Object.Destroy(surface.gameObject);
            if(walls) Object.Destroy(walls.gameObject);
            if(spray) Object.Destroy(spray);
        }

        public Vector3 ShowerHead => place.head;
        public int DeflectedJets => shower?.DeflectedJets??0;
        public byte Preset => shower?.Preset??0;
        public float FlushProgress => flush>0 ? 1-flush/FlushSeconds : 0;
        public float LoadKW => (shower?.LoadKW??0)+(flush>0 ? .18f : 0);

        public void Test(Ray ray,bool live,ref string nearest,ref float range)
        {
            var back=Quaternion.AngleAxis(-angle,lid.axis);
            var start=lid.pivot+back*(room.InverseTransformPoint(ray.origin)-lid.pivot);
            var shut=new Bounds(place.seat+Vector3.up*.021f,new(.43f,.055f,.57f));
            if(!shut.IntersectRay(new Ray(start,back*room.InverseTransformDirection(ray.direction)),out float hit) || hit<0 || hit>=range) return;
            (nearest,range)=(Lid,hit);
        }

        public bool Toggle(string circuit)
        {
            switch(circuit)
            {
                case Lid: raised=!raised; return true;
                case "Flush": if(flush<=0) flush=FlushSeconds; return true;
                default: return shower?.Toggle(circuit)??circuit is "Shower" or "Shower temperature";
            }
        }

        public bool? State(string circuit) => circuit switch
        {
            Lid=>raised, "Flush"=>flush>0, _=>shower!=null ? shower.State(circuit) : circuit is "Shower" or "Shower temperature" ? false : null
        };

        public string Describe(string circuit,FlightSettings chosen) => circuit switch
        {
            Lid=>raised ? "Close lid" : "Open lid", "Flush"=>flush>0 ? "Flushing" : "Flush", _=>shower?.Describe(circuit,chosen)
        };

        public void Stop()
        {
            flush=0;
            shower?.Stop();
        }

        public void Follow(bool running,bool lidOpen,byte temperature,bool flushing,float dt)
        {
            raised=lidOpen;
            if(!flushing) flush=0;
            else if(flush<=0) flush=FlushSeconds;
            shower?.Follow(running,false,temperature,false,0);
            Tick(dt,flushing);
        }

        public void Tick(float dt,bool flushing=false)
        {
            if(shower!=null)
            {
                shower.Tick(dt);
                bool running=shower.State("Shower")==true;
                wet=Mathf.MoveTowards(wet,running ? 1 : 0,dt/(running ? Soak : Dry));
                walls.enabled=wet>0;
                if(wet>0) damp.SetVector(wetId,new(wet,running ? 1 : 0));
            }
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
