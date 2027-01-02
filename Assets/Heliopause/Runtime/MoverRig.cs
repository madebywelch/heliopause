using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;

namespace Heliopause
{
    // What moves and glows on the earth mover: the earth behind the glass of the
    // canister and the ring of lamps round the mouth. Both say how full it is.
    // The own hose has one, and so has each in the hand of another pilot.
    sealed class MoverRig : System.IDisposable
    {
        internal static readonly Vector3 Fore=new(0,.034f,.176f);
        internal static readonly Quaternion Hold=Quaternion.Euler(0,72,0);
        const float Foot=.066f, Tall=.128f, Wide=.040f;
        const int Lamps=16;
        static readonly Vector3 Stand=new(-.104f,0,-.014f);
        internal static readonly Vector3 Spout=new(0,.122f,.292f);
        internal Transform Mouth { get; }
        readonly Expedition game;
        readonly Transform earth, crown;
        readonly Material glass, soil, lit, off;
        readonly MeshRenderer[] lamps=new MeshRenderer[Lamps];
        readonly Mesh pane, column, heap, bead;
        float shown, stir;

        internal MoverRig(Expedition game,Transform body)
        {
            this.game=game;
            Mouth=new GameObject("Mouth").transform;
            Mouth.SetParent(body,false);
            Mouth.localPosition=Spout;
            glass=new Material(Resources.Load<Shader>("MoverGlass")) { name="Canister glass" };
            soil=new Material(Resources.Load<Shader>("PackedSoil")) { name="Earth in the canister" };
            pane=Round("Canister glass",.0425f,Tall+.008f,0);
            column=Round("Earth",Wide,Tall,0);
            heap=Round("Crown of the earth",Wide,.0001f,.016f);
            MeshRenderer Part(string name,Mesh mesh,Material material,Vector3 at)
            {
                var go=new GameObject(name);
                go.transform.SetParent(body,false);
                go.transform.localPosition=at;
                go.AddComponent<MeshFilter>().sharedMesh=mesh;
                var draw=go.AddComponent<MeshRenderer>();
                draw.sharedMaterial=material;
                draw.shadowCastingMode=ShadowCastingMode.Off;
                return draw;
            }
            earth=Part("Earth",column,soil,Stand+Vector3.up*Foot).transform;
            crown=Part("Crown",heap,soil,Stand+Vector3.up*Foot).transform;
            Part("Glass",pane,glass,Stand+Vector3.up*(Foot-.004f));
            var shader=Shader.Find("Universal Render Pipeline/Lit");
            off=new Material(shader) { name="Lamp" };
            off.SetColor("_BaseColor",new Color(.03f,.035f,.035f));
            off.SetFloat("_Smoothness",.7f);
            lit=new Material(Resources.Load<Shader>("MoverLamp")) { name="Lamp, lit" };
            bead=Round("Lamp",.0062f,.004f,.0022f);
            for(int i=0;i<Lamps;i++)
            {
                var way=Quaternion.Euler(0,0,-360f*i/Lamps)*Vector3.up;
                lamps[i]=Part("Lamp",bead,off,new Vector3(0,.122f,.2915f)+way*.0665f);
                // They look back at the pilot, along the flare.
                lamps[i].transform.localRotation=Quaternion.FromToRotation(Vector3.up,(way*.55f+Vector3.back).normalized);
                lamps[i].transform.localPosition+=way*.0085f+Vector3.back*.004f;
            }
        }

        // A short column with a rounded top.
        static Mesh Round(string name,float radius,float height,float dome)
        {
            const int sides=28, rings=6;
            var points=new List<Vector3>();
            var normals=new List<Vector3>();
            var order=new List<int>();
            for(int side=0;side<=sides;side++)
            {
                float a=2*PI*side/sides;
                var way=new Vector3(Cos(a),0,Sin(a));
                points.Add(way*radius); points.Add(way*radius+Vector3.up*height);
                normals.Add(way); normals.Add(way);
                if(side==sides) continue;
                int n=side*2;
                order.AddRange(new[]{ n,n+1,n+2, n+2,n+1,n+3 });
            }
            int first=points.Count;
            for(int ring=0;ring<=rings;ring++)
            for(int side=0;side<=sides;side++)
            {
                float a=2*PI*side/sides, r=ring/(float)rings;
                var way=new Vector3(Cos(a),0,Sin(a));
                points.Add(way*(radius*r)+Vector3.up*(height+dome*(1-r*r)));
                normals.Add((way*(2*dome*r/radius)+Vector3.up).normalized);
                if(ring==rings || side==sides) continue;
                int n=first+ring*(sides+1)+side;
                order.AddRange(new[]{ n,n+1,n+sides+1, n+sides+1,n+1,n+sides+2 });
            }
            var mesh=new Mesh { name=name };
            mesh.SetVertices(points);
            mesh.SetNormals(normals);
            mesh.SetTriangles(order,0);
            return mesh;
        }

        internal void Tick(GroundTool.Work doing,float level,Color tint,float dt,float progress=0,float heat=0)
        {
            var at=game.Cutter.Place;
            shown=Lerp(shown,level,1-Exp(-9*dt));
            bool busy=doing!=GroundTool.Work.None;
            stir=MoveTowards(stir,busy?1:0,dt*4);
            bool some=shown>.004f;
            if(earth.gameObject.activeSelf!=some) { earth.gameObject.SetActive(some); crown.gameObject.SetActive(some); }
            // The load settles and shakes while the pump runs.
            float high=Tall*Clamp01(shown+.006f*stir*(PerlinNoise1D(Time.time*11)-.5f));
            earth.localScale=new Vector3(1,Max(.001f,high/Tall),1);
            crown.localPosition=Stand+Vector3.up*(Foot+high);
            crown.localScale=new Vector3(1,.5f+.5f*stir,1);
            crown.localRotation=Quaternion.Euler(0,Time.time*40*stir%360,0);
            soil.SetVector("_Tint",CrashPlume.Lit(CrashPlume.Tint(OceanWorld.World,at.x,at.y,0)));
            // One lamp for each part of the load. A light runs round while it works.
            int full=CeilToInt(shown*Lamps-.05f), runner=(int)(Time.time*17)%Lamps;
            if(doing==GroundTool.Work.Give) runner=Lamps-1-runner;
            // During a chip or cut the ring fills once per stroke. The chamber still shows the load.
            if(progress>0)
            {
                full=CeilToInt(progress*Lamps);
                runner=-1;
                tint=CabinLight.Cabin;
            }
            if(heat>0) full=Lamps;
            lit.SetColor("_Glow",Color.Lerp(tint*1.6f,new Color(6,.55f,.04f),heat));
            for(int i=0;i<Lamps;i++)
            {
                var wanted=i<full || i==0 || busy && i==runner?lit:off;
                if(lamps[i].sharedMaterial!=wanted) lamps[i].sharedMaterial=wanted;
            }
        }

        public void Dispose()
        {
            foreach(var o in new Object[] { glass,soil,lit,off,pane,column,heap,bead }) if(o) Object.Destroy(o);
        }
    }
}
