using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using static UnityEngine.Mathf;
using static Heliopause.ClawPreview;

namespace Heliopause
{
    // Until GroundOre lands the imported Mining is idle. The instance
    // property on GroundTool takes precedence when present.
    static class ClawPreview
    {
        internal static OreContact Mining => default;
    }

    internal struct OreContact
    {
        internal bool Aimed,Active;
        internal Vector3 Point,Normal,PiecePoint;
        internal float Progress,PieceRadius;
        internal int Serial;
        internal Matter Ore,PieceOre;
    }

    sealed partial class GroundTool
    {
        internal OreContact ClawContact
        {
            get
            {
                var m=Mining;
                return new OreContact { Aimed=m.Aimed,Ore=m.Ore,Active=m.Active,Point=m.Point,Normal=m.Normal,
                    Progress=m.Progress,Serial=m.Serial,PiecePoint=m.PiecePoint,PieceRadius=m.PieceRadius,PieceOre=m.PieceOre };
            }
        }
    }

    public sealed partial class HeldTools
    {
        OrePull pull;
        int lastPiece;

        void Mine(ClawRig rig,float dt)
        {
            var ore=game.Cutter.ClawContact;
            bool broke=ore.Serial!=lastPiece;
            lastPiece=ore.Serial;
            if(broke) game.Hands.Chip();
            if(!nose.Digging) { pull?.Stop(); return; }
            if(broke || ore.Active) pull??=new OrePull(game,rig);
            pull?.Tick(ore,broke,dt);
        }

        // Scene coordinates throughout. Only the destination follows the hand.
        internal sealed class OrePull
        {
            readonly Expedition game;
            readonly ClawRig rig;
            readonly GameObject root=new("Ore pull");
            readonly Mesh mesh=new() { name="Ore light" };
            readonly Material light=new(Resources.Load<Shader>("OreRay"));
            readonly List<Vector3> points=new(256);
            readonly List<Color> colours=new(256);
            readonly List<Vector2> uv=new(256);
            readonly List<int> triangles=new(384);
            readonly Mesh shard=Fracture();
            readonly Material stone=new(Resources.Load<Shader>("OreShard"));
            readonly Material grit=new(Resources.Load<Shader>("OreShard"));
            readonly MeshRenderer[] chips=new MeshRenderer[13];
            Vector3 contact,from,goal,face;
            float leap, strength;
            const float Travel=.39f;
            readonly Light spot;
            readonly Transform eye;
            Vector3 start, normal, side;
            float age=1, radius, clock;
            int seed;
            bool running;
            internal float Kick => 1-SmoothStep(0,1,age/.15f);

            internal OrePull(Expedition game,ClawRig rig)
            {
                this.game=game;
                this.rig=rig;
                eye=game.eyes.transform;
                root.AddComponent<MeshFilter>().sharedMesh=mesh;
                mesh.MarkDynamic();
                var draw=root.AddComponent<MeshRenderer>();
                draw.sharedMaterial=light;
                draw.shadowCastingMode=ShadowCastingMode.Off;
                spot=Child(root.transform,"Hot rock").gameObject.AddComponent<Light>();
                spot.range=.58f;
                spot.color=new Color(1,.49f,.21f);
                for(int i=0;i<chips.Length;i++)
                {
                    var chip=Child(root.transform,"Fracture").gameObject;
                    chip.AddComponent<MeshFilter>().sharedMesh=shard;
                    chips[i]=chip.AddComponent<MeshRenderer>();
                    chips[i].sharedMaterial=i==0?stone:grit;
                    chips[i].shadowCastingMode=ShadowCastingMode.Off;
                }
            }

            // Uneven cleaved waist, two chipped ends. Split the vertices at
            // each edge so that turning the stone brings up individual facets.
            static Mesh Fracture()
            {
                var vertices=new List<Vector3>();
                var indices=new List<int>();
                void Face(Vector3 a,Vector3 b,Vector3 c)
                {
                    if(Vector3.Dot(Vector3.Cross(b-a,c-a),a)<0) (b,c)=(c,b);
                    int n=vertices.Count;
                    vertices.Add(a); vertices.Add(b); vertices.Add(c);
                    indices.Add(n); indices.Add(n+1); indices.Add(n+2);
                }
                Vector3[] rim={new(.93f,.12f,.23f),new(.45f,-.14f,.72f),new(-.52f,.07f,.56f),
                    new(-.91f,-.12f,.14f),new(-.74f,.18f,-.58f),new(.16f,-.13f,-.74f),new(.8f,.04f,-.46f)};
                for(int i=0;i<rim.Length;i++)
                {
                    var a=rim[i]; var b=rim[(i+1)%rim.Length];
                    var ledge=new Vector3(.18f,.42f,-.06f);
                    Face(a,b,a*.64f+ledge);
                    Face(b,b*.64f+ledge,a*.64f+ledge);
                    Face(a*.64f+ledge,b*.64f+ledge,new(.11f,.61f,.14f));
                    Face(a,b,new(-.29f,-.62f,.08f));
                }
                var result=new Mesh { name="Split ore" };
                result.SetVertices(vertices);
                result.SetTriangles(indices,0);
                result.RecalculateNormals();
                return result;
            }

            internal void Dispose()
            {
                Object.Destroy(shard);
                Object.Destroy(stone);
                Object.Destroy(grit);
                Object.Destroy(mesh);
                Object.Destroy(light);
                Object.Destroy(root);
            }

            internal void Stop()
            {
                if(!running) return;
                root.SetActive(false);
                running=false;
                strength=0;
                age=1;
                if(rig.Mode==ClawMode.Dig) rig.Rest(ClawMode.Dig);
            }

            internal void Tick(OreContact ore,bool broke,float dt)
            {
                age+=dt;
                clock+=dt;
                if(broke)
                {
                    age=0;
                    seed=ore.Serial;
                    start=ore.PiecePoint;
                    normal=ore.Normal.sqrMagnitude>.5f?ore.Normal:(eye.position-start).normalized;
                    side=Vector3.Cross(normal,eye.up).normalized;
                    radius=Clamp(ore.PieceRadius*.18f,.032f,.055f);
                    stone.SetFloat("_Ore",(int)ore.PieceOre);
                }
                if(!ore.Active && age>=.48f && strength<=0) { Stop(); return; }
                if(!running) root.SetActive(true);
                running=true;
                float catchPiece=Max(0,1-Abs(age-Travel)/.085f);
                var lens=rig.Extract(SmoothStep(0,1,catchPiece));
                var mouth=rig.Mouth.position;
                points.Clear(); colours.Clear(); uv.Clear(); triangles.Clear();
                bool wet=game.weather.Surroundings?.Here.Submerged>.5f;
                float air=wet?1.3f:OceanWorld.HasAir(OceanWorld.World)?1:.16f;

                if(ore.Active)
                {
                    if(strength<=0) contact=goal=from=ore.Point;
                    if((ore.Point-goal).sqrMagnitude>.0025f || broke)
                    {
                        from=contact;
                        leap=0;
                    }
                    goal=ore.Point;
                    face=ore.Normal;
                    grit.SetFloat("_Ore",(int)ore.Ore);
                }
                leap=Min(1,leap+dt/.105f);
                contact=Vector3.Lerp(from,goal,leap)+face*(4*leap*(1-leap)*Min(.14f,Vector3.Distance(from,goal)*.42f));
                // Bridge the short receipt gap, then let the last contact die away.
                if(ore.Active) strength=1;
                else if(age>.11f) strength=MoveTowards(strength,0,dt*6);
                if(strength>0) Shine(ore,lens,air);
                spot.enabled=strength>0;
                spot.transform.position=contact+face*.16f;
                spot.intensity=.48f*strength;

                float t=Clamp01(age/Travel);
                chips[0].enabled=t<1;
                if(t<1)
                {
                    float spin=seed*71;
                    var part=chips[0].transform;
                    part.rotation=Quaternion.Euler(spin+t*230,spin*2+t*95,t*130);
                    float u=Clamp01(t/.82f);
                    float swallow=InverseLerp(.82f,1,t);
                    var bow=normal*.22f+eye.up*.17f+side*(.13f*Sin(spin));
                    part.position=Flight(start,mouth,bow,u)+swallow*(lens-mouth);
                    part.localScale=Vector3.one*(radius*(1-SmoothStep(0,1,swallow)));
                }
                for(int i=1;i<chips.Length;i++)
                {
                    chips[i].enabled=strength>0;
                    if(strength<=0) continue;
                    float u=Repeat(clock*(1.85f+.13f*(i%5))+i*.618f,1);
                    var part=chips[i].transform;
                    float spin=i*137+u*420;
                    var bow=face*.14f+eye.right*(.15f*Sin(i*5))+eye.up*(.15f*Cos(i*9));
                    part.position=Flight(contact,mouth,bow,u);
                    part.rotation=Quaternion.Euler(spin,spin*2,i*71);
                    part.localScale=new Vector3(1,.42f,.57f)*((.009f+.003f*(i%4))*strength);
                    Puff(part.position,.021f,new Color(.08f,.42f,.63f)*strength);
                }
                mesh.Clear();
                mesh.SetVertices(points);
                mesh.SetColors(colours);
                mesh.SetUVs(0,uv);
                mesh.SetTriangles(triangles,0);
            }

            Vector3 Flight(Vector3 source,Vector3 mouth,Vector3 bow,float u)
            {
                // Approach along the bore for the last few centimetres.
                float v=1-u;
                var approach=rig.Root.TransformVector(Vector3.forward*.14f);
                return Vector3.Lerp(source,mouth,u*u*(3-2*u))+3*u*v*(v*bow+u*approach);
            }

            void Shine(OreContact ore,Vector3 lens,float air)
            {
                float p=ore.Progress;
                var at=contact+face*.016f;
                var ray=new Color(.19f,.76f,1)*strength;
                var ember=new Color(1,.26f,.055f)*strength;
                var across=Vector3.Cross(face,eye.up).normalized;
                var previous=lens;
                for(int i=1;i<=18;i++)
                {
                    float u=i/18f;
                    float jitter=4*u*(1-u);
                    float bend=.019f*Sin(9*u+clock*7)+.011f*Sin(47*i+clock*28);
                    var next=Vector3.Lerp(lens,at,u)+jitter*(eye.right*bend+eye.up*(.015f*Cos(23*i+clock*21)));
                    Line(previous,next,.034f,ray*(.32f*air));
                    Line(previous,next,.009f,ray*3.4f);
                    if(i==14 || i==16)
                    {
                        float sign=i==14?1:-1;
                        var fork=next+across*(sign*.076f)+face*.035f;
                        Line(next,fork,.005f,ray*1.4f);
                        Line(fork,at+across*(sign*.14f),.004f,ray);
                    }
                    previous=next;
                }
                Puff(at,.22f,ember*.64f);
                Puff(at,.064f,new Color(4,1.6f,.55f)*strength);
                for(int i=0;i<6;i++)
                {
                    var way=Quaternion.AngleAxis(i*60+15*Sin(i*17),face)*across;
                    var a=at;
                    for(int j=0;j<3;j++)
                    {
                        float grow=Clamp01(p*3.6f-j-i*.1f);
                        if(grow<=0) break;
                        var b=a+grow*(way*.055f+Vector3.Cross(way,face)*(.032f*Sin(7*i+4*j)));
                        Line(a,b,.008f-j*.0018f,ember*(1.7f-.4f*j));
                        a=b;
                    }
                }
                for(int i=0;i<15;i++)
                {
                    float u=Repeat(clock*(1.1f+i*.034f)+i*.618f,1);
                    var drift=face*.24f+across*(.22f*Sin(i*8))+Vector3.up*(.19f*Cos(i*5)+.14f);
                    Puff(at+drift*u,i%3==0?.012f:.055f+.08f*u,ray*(air*(1-u)*(i%3==0?1.4f:.14f)));
                }
            }

            void Puff(Vector3 at,float r,Color tint) => Quad(at-eye.right*r,at+eye.right*r,eye.up*r,tint,1);

            void Line(Vector3 a,Vector3 b,float r,Color tint) =>
                Quad(a,b,Vector3.Cross(b-a,eye.position-a).normalized*r,tint,0);

            void Quad(Vector3 a,Vector3 b,Vector3 wide,Color tint,float end)
            {
                int n=points.Count;
                points.Add(a-wide); points.Add(a+wide); points.Add(b+wide); points.Add(b-wide);
                uv.Add(new(-end,-1)); uv.Add(new(-end,1)); uv.Add(new(end,1)); uv.Add(new(end,-1));
                for(int i=0;i<4;i++) colours.Add(tint);
                triangles.Add(n); triangles.Add(n+1); triangles.Add(n+2);
                triangles.Add(n); triangles.Add(n+2); triangles.Add(n+3);
            }
        }
    }
}
