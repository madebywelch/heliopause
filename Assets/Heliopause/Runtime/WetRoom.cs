using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;

namespace Heliopause
{
    // Coordinates are the same ship-space metres used by cabin.py. The four
    // moving meshes arrive with a common FBX origin, not a local joint frame.
    sealed class WetRoom
    {
        const float FlushSeconds=2.4f;
        static readonly float[] Temperatures={18,33,39};
        static readonly string[] Settings={"COOL","WARM","HOT"};
        readonly Joint heat, valve, lid, button;
        readonly Material water;
        readonly Mesh streams;
        readonly MeshRenderer renderer;
        int preset=1;
        float flowAngle, heatAngle, travel, flush, head, tail;
        bool running, raised;

        sealed class Joint
        {
            readonly Transform mesh;
            readonly Vector3 center;
            readonly Quaternion rotation;
            readonly Vector3 origin;
            readonly Bounds bounds;
            float lastAngle, lastDepth;

            public Joint(Transform cabin,string name,Vector3 center,float padding)
            {
                mesh=cabin.Find(name);
                this.center=center;
                rotation=mesh.rotation;
                origin=mesh.position;
                bounds=mesh.GetComponent<MeshRenderer>().bounds;
                bounds.Expand(2*padding);
            }

            public void Pose(float angle,float depth=0)
            {
                if(lastAngle==angle && lastDepth==depth) return;
                lastAngle=angle;
                lastDepth=depth;
                var q=Quaternion.AngleAxis(angle,Vector3.right);
                mesh.SetPositionAndRotation(center+q*(origin-center)-Vector3.right*depth,q*rotation);
            }

            public void Test(Ray ray,string action,ref string nearest,ref float range)
            {
                var inverse=Quaternion.AngleAxis(-lastAngle,Vector3.right);
                var start=center+inverse*(ray.origin-center)+Vector3.right*lastDepth;
                if(!bounds.IntersectRay(new Ray(start,inverse*ray.direction),out float hit) || hit<0 || hit>=range) return;
                nearest=action;
                range=hit;
            }
        }

        public WetRoom(Transform ship,Transform cabin,Shader shader)
        {
            heat=new Joint(cabin,"ShowerHeat",new(-1.553f,1.173f,-2.835f),.032f);
            valve=new Joint(cabin,"ShowerValve",new(-1.553f,1.173f,-2.603f),.032f);
            button=new Joint(cabin,"FlushButton",new(-1.557f,.92f,-3.885f),.027f);
            lid=new Joint(cabin,"ToiletLid",new(-1.248f,.505f,-4.120f),.005f);
            water=new Material(shader);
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

        // Four litres/minute and 4.18 kJ per litre per degree above cold feed.
        public float LoadKW => (running ? .09f+4f/60*4.18f*(Temperatures[preset]-Temperatures[0]) : 0)
                               +(flush>0 ? .18f : 0);

        public void Test(Ray ray,bool live,ref string nearest,ref float range)
        {
            lid.Test(ray,"Toilet lid",ref nearest,ref range);
            if(!live) return;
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

        public string Describe(string circuit) => circuit switch
        {
            "Toilet lid"=>raised ? "Close lid" : "Open lid",
            "Shower temperature"=>$"Temperature    {Settings[preset]}    {Temperatures[preset]*1.8f+32:0} °F",
            "Shower"=>running ? $"Shower    4 L/min    {Temperatures[preset]*1.8f+32:0} °F" : "Start shower",
            "Flush"=>flush>0 ? "Flushing" : "Flush",
            _=>null
        };

        public void Stop()
        {
            running=false;
            flush=0;
        }

        public void Tick(float dt)
        {
            heatAngle=Mathf.MoveTowards(heatAngle,(preset-1)*70,dt*354);
            flowAngle=Mathf.MoveTowards(flowAngle,running ? 140 : 0,dt*465);
            travel=Mathf.MoveTowards(travel,raised ? 1 : 0,dt*1.78f);
            flush=Mathf.Max(0,flush-dt);
            heat.Pose(heatAngle);
            valve.Pose(flowAngle);
            lid.Pose(-94*Mathf.SmoothStep(0,1,travel));
            button.Pose(0,.008f*Mathf.Clamp01(flush*6)*Mathf.Clamp01((FlushSeconds-flush)*12));
            // Let the last droplets finish their flight after the valve closes.
            if(running) tail=0;
            else tail=Mathf.Min(1,tail+dt/.51f);
            if(running || head>0) head=Mathf.Min(1,head+dt/.51f);
            if(tail>=1) head=0;
            renderer.enabled=head>0 || travel>0 || flush>0;
            if(renderer.enabled)
                water.SetVector("_Cycle",new(head,tail,flush>0 ? 1-flush/FlushSeconds : 0,flush>0 ? 1 : 0));
        }

        static Mesh WaterMesh()
        {
            // One static mesh, one transparent draw. The shader advances each
            // jet independently and lowers the basin surface during a flush.
            var vertices=new List<Vector3>(1600);
            var uv=new List<Vector4>(1600);
            var indices=new List<int>(4500);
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
            Vector3 spray=new(-1.165f,1.9585f,-3.076f);
            int nozzle=0;
            foreach(var (r,count) in new[]{(.029f,6),(.059f,12),(.090f,18)})
            {
                for(int j=0;j<count;j++)
                {
                    float a=2*Mathf.PI*j/count;
                    Vector3 radial=new(Mathf.Cos(a),0,Mathf.Sin(a));
                    var begin=spray+radial*r;
                    float phase=Mathf.Repeat(++nozzle*.618034f,1);
                    var end=spray+radial*(r*(2.16f+.58f*phase));
                    end+=Vector3.Cross(radial,Vector3.up)*(.012f*Mathf.Sin(phase*54));
                    end.y=.1065f;
                    // Sample the parabola in equal time steps. Only the narrow
                    // ribbon turns toward the camera, so the jets keep their origins.
                    const int segments=16;
                    for(int step=0;step<=segments;step++)
                    {
                        float t=(float)step/segments;
                        var center=Vector3.Lerp(begin,end,t);
                        center.y=Mathf.Lerp(begin.y,end.y,t*(.31f+.69f*t));
                        int i=vertices.Count;
                        Add(center,t,-1,0,phase);
                        Add(center,t,1,0,phase);
                        if(step>0) Quad(i-2,i-1,i+1,i);
                    }
                    Surface(end,.034f,.034f,1,phase);
                }
            }
            Vector3 basin=new(-1.248f,.343f,-3.894f);
            Surface(basin,.097f,.114f,2);
            // Flush film follows the inner elliptical profile of the porcelain.
            for(int i=0;i<=48;i++)
            {
                float u=i/48f, a=u*2*Mathf.PI;
                Vector3 radial=new(.853f*Mathf.Cos(a),0,Mathf.Sin(a));
                int index=vertices.Count;
                Add(basin+radial*.103f,u,0,3);
                Add(basin+radial*.139f+Vector3.up*.043f,u,.55f,3);
                Add(basin+radial*.15f+Vector3.up*.078f,u,1,3);
                if(i==0) continue;
                Quad(index-3,index-2,index+1,index);
                Quad(index-2,index-1,index+2,index+1);
            }
            var mesh=new Mesh { name="Shower jets and flush" };
            mesh.SetVertices(vertices);
            mesh.SetUVs(0,uv);
            mesh.SetTriangles(indices,0);
            return mesh;
        }
    }
}
