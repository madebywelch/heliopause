using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Coordinates are the same ship-space metres used by cabin.py. The four
    // moving meshes arrive with a common FBX origin, not a local joint frame.
    sealed class WetRoom : IWashroom
    {
        const float FlushSeconds=2.4f;
        static readonly float[] Temperatures={18,33,39};
        static readonly string[] Settings={"COOL","WARM","HOT"};
        // Touch plates work the water of the Kestrel. Only the old rig has knobs.
        readonly Joint heat, valve, lid, button;
        readonly Material water;
        readonly Mesh streams;
        readonly MeshRenderer renderer;
        int preset=1;
        float flowAngle, heatAngle, travel, flush, head, tail;
        bool running, raised, trackingSuit;

        // The suit's FBX parts are reparented onto the animated pivots at startup.
        // Bind in the rest pose once so contacts follow sleeves, gloves and boots,
        // including the hidden first-person helmet, without physics colliders.
        const int Steps=16;
        readonly int jetCount;
        readonly bool kestrel;
        readonly Vector3 rose;
        static readonly int HitId=Shader.PropertyToID("_Hit"), NormalId=Shader.PropertyToID("_Normal");
        readonly Transform ship, suit;
        readonly List<(Transform bone,Vector3 local,float radius)> suitParts=new(44);
        readonly Vector3[] centers;
        readonly Vector4[] hits, normals;
        readonly Vector3[] trajectories;
        public Vector3 ShowerHead => rose;
        public byte Preset => (byte)preset;
        public int DeflectedJets { get; private set; }
        public float FlushProgress => flush>0 ? 1-flush/FlushSeconds : 0;

        void BindSuit()
        {
            if(!suit) return;
            var meshes=suit.GetComponentsInChildren<MeshRenderer>(true);
            void Pad(string mesh,float x,float y,float z,float radius)
            {
                foreach(var renderer in meshes)
                {
                    if(renderer.name!=mesh) continue;
                    Vector3 rest=suit.TransformPoint(-x,y,-z);
                    suitParts.Add((renderer.transform,renderer.transform.InverseTransformPoint(rest),radius));
                    return;
                }
            }
            Pad("SuitHelmet",0,1.588f,-.014f,.17f);
            Pad("SuitHelmet",0,1.593f,.051f,.147f);
            Pad("Chest",0,1.209f,-.108f,.173f);
            Pad("Chest",0,1.284f,.028f,.155f);
            foreach(int s in new[]{-1,1})
            {
                var side=s<0 ? "Left" : "Right";
                Pad("Chest",s*.093f,1.144f,.045f,.135f);
                Pad("Chest",s*.101f,.973f,.023f,.13f);
                Pad(side+"Arm",s*.233f,1.318f,0,.102f);
                Pad(side+"Arm",s*.262f,1.197f,.015f,.092f);
                Pad(side+"Arm",s*.288f,1.074f,.039f,.078f);
                Pad(side+"Forearm",s*.284f,1.021f,.104f,.076f);
                Pad(side+"Forearm",s*.278f,.954f,.185f,.068f);
                Pad(side+"Glove",s*.265f,.867f,.268f,.059f);
                Pad(side+"Glove",s*.257f,.806f,.302f,.052f);
                Pad(side+"Leg",s*.116f,.821f,.004f,.129f);
                Pad(side+"Leg",s*.127f,.664f,.023f,.113f);
                Pad(side+"Shin",s*.139f,.491f,.067f,.113f);
                Pad(side+"Shin",s*.15f,.337f,.009f,.101f);
                Pad(side+"Shin",s*.155f,.196f,.008f,.086f);
                Pad(side+"Shin",s*.156f,.088f,.068f,.092f);
                Pad(side+"Shin",s*.156f,.076f,.181f,.084f);
            }
        }

        void Deflect()
        {
            DeflectedJets=0;
            bool near=head>0 && suit && suit.gameObject.activeInHierarchy &&
                      (ship.InverseTransformPoint(suit.position)-rose).sqrMagnitude<4.30f;
            // Clear the uploaded contacts once on exit, even if the final droplets
            // have already passed them and the live interception count is zero.
            if(!near && !trackingSuit) return;
            trackingSuit=near;
            girth=PilotBody.Undressed ? .8f : 1;
            if(near)
                for(int i=0;i<centers.Length;i++)
                {
                    var pad=suitParts[i];
                    centers[i]=ship.InverseTransformPoint(pad.bone.TransformPoint(pad.local));
                }

            for(int jet=0;jet<jetCount;jet++)
            {
                hits[jet]=Vector4.zero;
                if(!near) continue;
                int first=jet*(Steps+1);
                for(int k=0;k<Steps;k++)
                {
                    Vector3 a=trajectories[first+k], b=trajectories[first+k+1];
                    if(!Contact(a,b,out var point,out var normal,out float t)) continue;
                    float arrival=(k+t)/Steps;
                    hits[jet]=new Vector4(point.x,point.y,point.z,arrival);
                    normals[jet]=normal;
                    if(arrival<=head && arrival>=tail) DeflectedJets++;
                    break;
                }
            }
            water.SetVectorArray(HitId,hits);
            water.SetVectorArray(NormalId,normals);
        }

        // Without the suit he is as much thinner.
        float girth=1;

        // First intersection on a short segment of a ballistic jet. Only the
        // nearest surface receives spray. Nothing continues to the grate behind it.
        bool Contact(Vector3 a,Vector3 b,out Vector3 point,out Vector3 normal,out float t)
        {
            Vector3 delta=b-a;
            float length2=delta.sqrMagnitude;
            int nearest=-1;
            t=1;
            for(int i=0;i<centers.Length;i++)
            {
                float r=girth*suitParts[i].radius;
                Vector3 center=centers[i];
                if(center.y-r>a.y || center.y+r<b.y) continue;
                Vector3 d=center-a;
                float along=Vector3.Dot(d,delta);
                float discriminant=along*along-length2*(d.sqrMagnitude-r*r);
                if(discriminant<0) continue;
                float hit=(along-Mathf.Sqrt(discriminant))/length2;
                if(hit<0 || hit>t) continue;
                nearest=i;
                t=hit;
            }
            point=a+delta*t;
            normal=nearest>=0 ? (point-centers[nearest]).normalized : Vector3.up;
            return nearest>=0;
        }

        sealed class Joint
        {
            readonly Transform mesh;
            readonly Vector3 center,axis;
            readonly Quaternion rotation;
            readonly Vector3 origin;
            readonly Bounds bounds;
            float lastAngle, lastDepth;

            public Joint(Transform cabin,string name,Vector3 center,float padding,KestrelInterior interior=null,Vector3? axis=null)
            {
                mesh=cabin.Find(name);
                this.center=center;
                this.axis=axis??Vector3.right;
                rotation=mesh.rotation;
                origin=mesh.position;
                bounds=interior?.Envelope(name)??mesh.GetComponent<MeshRenderer>().bounds;
                bounds.Expand(2*padding);
            }

            public void Pose(float angle,float depth=0)
            {
                if(lastAngle==angle && lastDepth==depth) return;
                lastAngle=angle;
                lastDepth=depth;
                var q=Quaternion.AngleAxis(angle,axis);
                mesh.SetPositionAndRotation(center+q*(origin-center)-Vector3.right*depth,q*rotation);
            }

            public void Test(Ray ray,string action,ref string nearest,ref float range)
            {
                var inverse=Quaternion.AngleAxis(-lastAngle,axis);
                var start=center+inverse*(ray.origin-center)+Vector3.right*lastDepth;
                if(!bounds.IntersectRay(new Ray(start,inverse*ray.direction),out float hit) || hit<0 || hit>=range) return;
                nearest=action;
                range=hit;
            }
        }

        // The shower of the Kestrel alone, for a washroom of another ship. The frame
        // carries this head to that one.
        internal static readonly Vector3 CutterRose=new(-2.912f,1.959f,-2.296f);
        internal WetRoom(Transform frame,Shader shader,Transform suit) : this(frame,null,shader,suit,null,true) {}

        public WetRoom(Transform ship,Transform cabin,Shader shader,Transform suit,KestrelInterior interior=null) :
            this(ship,cabin,shader,suit,interior,interior!=null) {}

        WetRoom(Transform ship,Transform cabin,Shader shader,Transform suit,KestrelInterior interior,bool kestrel)
        {
            this.ship=ship;
            this.suit=suit;
            BindSuit();
            centers=new Vector3[suitParts.Count];
            this.kestrel=kestrel;
            jetCount=kestrel?75:36;
            hits=new Vector4[jetCount];
            normals=new Vector4[jetCount];
            trajectories=new Vector3[jetCount*(Steps+1)];
            if(kestrel)
            {
                rose=CutterRose;
                if(cabin) lid=new Joint(cabin,"Lid",new(-3.398f,.455f,-4.647f),.005f,interior,Vector3.back);
            }
            else
            {
                rose=new(-1.165f,1.9585f,-3.076f);
                heat=new Joint(cabin,"ShowerHeat",new(-1.553f,1.173f,-2.835f),.032f);
                valve=new Joint(cabin,"ShowerValve",new(-1.553f,1.173f,-2.603f),.032f);
                button=new Joint(cabin,"FlushButton",new(-1.557f,.92f,-3.885f),.027f);
                lid=new Joint(cabin,"ToiletLid",new(-1.248f,.505f,-4.120f),.005f);
            }
            water=new Material(shader);
            if(kestrel) water.SetVector("_Pool",new(-3.115f,-4.647f,1.33f,.285f));
            water.SetVectorArray(HitId,hits);
            water.SetVectorArray(NormalId,normals);
            streams=WaterMesh();
            var go=new GameObject("Recirculating water");
            go.transform.SetParent(ship,false);
            go.AddComponent<MeshFilter>().sharedMesh=streams;
            renderer=go.AddComponent<MeshRenderer>();
            renderer.sharedMaterial=water;
            renderer.shadowCastingMode=ShadowCastingMode.Off;
            renderer.receiveShadows=false;
            renderer.enabled=false;
        }

        public void Dispose()
        {
            Object.Destroy(streams);
            Object.Destroy(water);
            if(renderer) Object.Destroy(renderer.gameObject);
        }

        // Heating water takes 4.18 kJ per litre per degree above cold feed.
        public float LoadKW => (running ? .09f+WaterState.ShowerRate/60f*4.18f*(Temperatures[preset]-Temperatures[0]) : 0)
                               +(flush>0 ? .18f : 0);

        public void Test(Ray ray,bool live,ref string nearest,ref float range)
        {
            lid?.Test(ray,"Toilet lid",ref nearest,ref range);
            if(!live || kestrel) return;
            heat.Test(ray,"Shower temperature",ref nearest,ref range);
            valve.Test(ray,"Shower",ref nearest,ref range);
            button.Test(ray,"Flush",ref nearest,ref range);
        }

        public bool Toggle(string circuit)
        {
            switch(circuit)
            {
                case "Toilet lid": raised=!raised; return true;
                case "Shower temperature": preset=(preset+1)%Temperatures.Length; return true;
                case "Shower": running=!running; return true;
                case "Flush":
                    if(flush<=0) flush=FlushSeconds;
                    return true;
                default: return false;
            }
        }

        public bool? State(string circuit) => circuit switch
        {
            "Toilet lid"=>raised,
            "Shower"=>running,
            "Shower temperature"=>preset>0,
            "Flush"=>flush>0,
            _=>null
        };

        public string Describe(string circuit,FlightSettings chosen) => circuit switch
        {
            "Toilet lid"=>raised ? "Close lid" : "Open lid",
            "Shower temperature"=>$"Temperature    {Settings[preset]}    {chosen.Heat(Temperatures[preset]*1.8f+32)}",
            "Shower"=>running ? $"Shower    {WaterState.ShowerRate} L/min    {chosen.Heat(Temperatures[preset]*1.8f+32)}" : "Start shower",
            "Flush"=>flush>0 ? "Flushing" : "Flush",
            _=>null
        };

        public void Stop()
        {
            running=false;
            flush=0;
        }

        public void Follow(bool shower,bool lidOpen,byte temperature,bool flushing,float dt)
        {
            running=shower;
            raised=lidOpen;
            preset=temperature;
            if(!flushing) flush=0;
            else if(flush<=0) flush=FlushSeconds;
            Tick(dt,flushing);
        }

        public void Tick(float dt,bool flushing=false)
        {
            heatAngle=Mathf.MoveTowards(heatAngle,(preset-1)*70,dt*354);
            flowAngle=Mathf.MoveTowards(flowAngle,running ? 140 : 0,dt*465);
            travel=Mathf.MoveTowards(travel,raised ? 1 : 0,dt*1.78f);
            // A visitor holds the final pose until the captain clears the
            // flush bit. A late snapshot must not restart the animation.
            flush=Mathf.Max(flushing?.001f:0,flush-dt);
            heat?.Pose(heatAngle);
            valve?.Pose(flowAngle);
            lid?.Pose((kestrel?-91:-94)*Mathf.SmoothStep(0,1,travel));
            button?.Pose(0,.008f*Mathf.Clamp01(flush*6)*Mathf.Clamp01((FlushSeconds-flush)*12));
            // Let the last droplets finish their flight after the valve closes.
            if(running) tail=0;
            else tail=Mathf.Min(1,tail+dt/.51f);
            if(running || head>0) head=Mathf.Min(1,head+dt/.51f);
            if(tail>=1) head=0;
            Deflect();
            renderer.enabled=head>0 || travel>0 || flush>0;
            if(renderer.enabled)
                water.SetVector("_Cycle",new(head,tail,FlushProgress,flush>0 ? 1 : 0));
        }

        Mesh WaterMesh()
        {
            // One static mesh, one transparent draw. The shader advances each
            // jet independently and lowers the basin surface during a flush.
            var vertices=new List<Vector3>(2400);
            var uv=new List<Vector4>(2400);
            var indices=new List<int>(7200);
            void Quad(int a,int b,int c,int d)
            {
                indices.Add(a); indices.Add(b); indices.Add(c);
                indices.Add(a); indices.Add(c); indices.Add(d);
            }
            void Add(Vector3 point,float u,float v,float kind,float phase=0)
            {
                vertices.Add(point);
                uv.Add(new Vector4(u,v,kind,phase));
            }
            void Surface(Vector3 center,float x,float z,float kind,float phase=0)
            {
                int i=vertices.Count;
                Add(center+new Vector3(-x,0,-z),-1,-1,kind,phase);
                Add(center+new Vector3(-x,0,z),-1,1,kind,phase);
                Add(center+new Vector3(x,0,z),1,1,kind,phase);
                Add(center+new Vector3(x,0,-z),1,-1,kind,phase);
                Quad(i,i+1,i+2,i+3);
            }

            int nozzle=0;
            for(int ring=1;ring<=(kestrel?5:3);ring++)
            {
                int count=(kestrel?5:6)*ring;
                float r=kestrel?.029f*ring:ring==1?.029f:ring==2?.059f:.090f;
                for(int j=0;j<count;j++)
                {
                    float a=2*Mathf.PI*j/count+(kestrel?.141f*ring:0);
                    Vector3 radial=kestrel ? new(-Mathf.Sin(a),0,-Mathf.Cos(a)) : new(Mathf.Cos(a),0,Mathf.Sin(a));
                    var begin=rose+radial*r;
                    float phase=Mathf.Repeat((nozzle+1)*.618034f,1);
                    var end=rose+radial*(r*(kestrel?1.68f+.32f*phase:2.16f+.58f*phase));
                    end+=Vector3.Cross(radial,Vector3.up)*(.012f*Mathf.Sin(phase*54));
                    end.y=kestrel?.071f:.1065f;
                    // Sample the parabola in equal time steps. Only the narrow
                    // ribbon turns toward the camera, so the jets keep their origins.
                    for(int step=0;step<=Steps;step++)
                    {
                        float t=(float)step/Steps;
                        var center=Vector3.Lerp(begin,end,t);
                        center.y=Mathf.Lerp(begin.y,end.y,t*(.31f+.69f*t));
                        trajectories[nozzle*(Steps+1)+step]=center;
                        int i=vertices.Count;
                        Add(center,t,-1,0,nozzle);
                        Add(center,t,1,0,nozzle);
                        if(step>0) Quad(i-2,i-1,i+1,i);
                    }
                    Surface(end,.034f,.034f,1,nozzle);
                    // Contact spray. The vertex shader offsets these billboards
                    // along the struck surface normal, then lets gravity take over.
                    for(int drop=0;drop<3;drop++)
                        Surface(end,0,0,4+drop,nozzle);
                    nozzle++;
                }
            }
            if(lid!=null) Bowl(vertices,uv,indices,kestrel);
            var mesh=new Mesh { name="Shower jets and flush" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0,uv);
            mesh.SetTriangles(indices,0);
            var bounds=mesh.bounds;
            bounds.Expand(.42f);
            mesh.bounds=bounds;
            return mesh;
        }

        internal static readonly Vector3 CutterBowl=new(-3.115f,.285f,-4.647f);

        // The water that stands in the bowl and the film of a flush.
        internal static void Bowl(List<Vector3> vertices,List<Vector4> uv,List<int> indices,bool kestrel)
        {
            void Quad(int a,int b,int c,int d)
            {
                indices.Add(a); indices.Add(b); indices.Add(c);
                indices.Add(a); indices.Add(c); indices.Add(d);
            }
            void Add(Vector3 point,float u,float v,float kind)
            {
                vertices.Add(point);
                uv.Add(new Vector4(u,v,kind,0));
            }
            Vector3 basin=kestrel ? CutterBowl : new(-1.248f,.343f,-3.894f);
            // Concentric rings provide enough geometry for a shallow whirlpool.
            const int rings=8, slices=48;
            int pool=vertices.Count;
            Add(basin,0,0,2);
            for(int ring=1;ring<=rings;ring++)
                for(int j=0;j<slices;j++)
                {
                    float a=j*2*Mathf.PI/slices;
                    float r=(float)ring/rings, x=r*Mathf.Cos(a), z=r*Mathf.Sin(a);
                    int v=vertices.Count, next=j==slices-1 ? v-slices+1 : v+1;
                    Add(basin+new Vector3(x*.1f,0,z*.119f),x,z,2);
                    if(ring>1) Quad(v-slices,next-slices,next,v);
                    else { indices.Add(pool); indices.Add(next); indices.Add(v); }
                }
            // Flush film follows the inner elliptical profile of the porcelain.
            for(int i=0;i<=slices;i++)
            {
                float u=(float)i/slices, a=u*2*Mathf.PI;
                Vector3 radial=new((kestrel?1.33f:.853f)*Mathf.Cos(a),0,Mathf.Sin(a));
                int index=vertices.Count;
                Add(basin+radial*(kestrel?.141f:.103f),u,0,3);
                Add(basin+radial*(kestrel?.165f:.140f)+Vector3.up*(kestrel?.055f:.0425f),u,.55f,3);
                Add(basin+radial*(kestrel?.171f:.157f)+Vector3.up*(kestrel?.105f:.076f),u,1,3);
                if(i==0) continue;
                Quad(index-3,index-2,index+1,index);
                Quad(index-2,index-1,index+2,index+1);
            }
        }
    }
}
