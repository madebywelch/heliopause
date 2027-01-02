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
        internal IReadOnlyList<Vector3> Way;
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
                return new OreContact { Way=m.Way,Aimed=m.Aimed,Ore=m.Ore,Active=m.Active,Point=m.Point,Normal=m.Normal,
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
            const int GritCount=12;
            readonly MeshRenderer[] chips;
            readonly Matrix4x4[] poses;
            Vector3 contact,from,goal,face;
            float leap, strength;
            // In metres, smaller than the opening of the nose.
            const float Travel=.39f, Bite=.019f;
            readonly Light spot;
            readonly Transform eye;
            Vector3 start, normal;
            float age=1, radius, clock;
            int seed;
            bool running, iron, ironPiece;
            internal float Kick => 1-SmoothStep(0,1,age/.15f);

            internal OrePull(Expedition game,ClawRig rig,bool remote=false)
            {
                this.game=game;
                pilot=game.GetComponent<CharacterController>();
                this.rig=rig;
                eye=game.eyes.transform;
                root.AddComponent<MeshFilter>().sharedMesh=mesh;
                mesh.MarkDynamic();
                var draw=root.AddComponent<MeshRenderer>();
                draw.sharedMaterial=light;
                draw.shadowCastingMode=ShadowCastingMode.Off;
                spot=Child(root.transform,"Hot rock").gameObject.AddComponent<Light>();
                // Only the rock under the beam is hot, the rest of the face stays dark.
                spot.range=.26f;
                spot.color=new Color(1,.49f,.21f);
                // Remote hoses tick once per displayed frame. Keep the receipt
                // separate because it can come from a different ore.
                if(remote && SystemInfo.supportsInstancing)
                {
                    grit.enableInstancing=true;
                    poses=new Matrix4x4[GritCount];
                }
                chips=new MeshRenderer[poses==null?GritCount+1:1];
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

            // Plain is for the many behind the nearest few: the same beam and piece
            // along the straight segments that the miner's own machine has found
            // clear, without one physics query, a light or loose grit.
            internal void Tick(OreContact ore,bool broke,float dt,bool plain=false)
            {
                age+=dt;
                clock+=dt;
                if(broke)
                {
                    piece.SetWay(beam.way);
                    age=0;
                    seed=ore.Serial;
                    ironPiece=ore.PieceOre==Matter.Iron;
                    // The receipt can be buried in the cut, and Mining may
                    // already be describing the next face. Leave from the old one.
                    start=strength>0?goal:ore.PiecePoint;
                    normal=strength>0?face:(eye.position-start).normalized;
                    radius=Clamp(ore.PieceRadius*.18f,.032f,.055f);
                    stone.SetFloat("_Ore",(int)ore.PieceOre);
                }
                if(!ore.Active && age>=.48f && strength<=0) { Stop(); return; }
                if(!running) root.SetActive(true);
                running=true;
                var lens=rig.Beam();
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
                    beam.SetWay(ore.Way);
                    goal=ore.Point;
                    face=ore.Normal;
                    // Keep the last material through the receipt gap and fade.
                    iron=ore.Ore==Matter.Iron;
                    grit.SetFloat("_Ore",(int)ore.Ore);
                }
                leap=Min(1,leap+dt/.105f);
                contact=Vector3.Lerp(from,goal,leap)+face*(4*leap*(1-leap)*Min(.14f,Vector3.Distance(from,goal)*.42f));
                // Bridge the short receipt gap, then let the last contact die away.
                if(ore.Active) strength=1;
                else if(age>.11f) strength=MoveTowards(strength,0,dt*6);
                bool lit=strength>0 && (plain || Clear(lens,mouth,.04f));
                if(plain) { if(lit) beam.Straight(mouth,contact+face*.125f); }
                else if(lit && !Route(beam,mouth,contact,face))
                {
                    // A lip may block the leap between two reachable faces.
                    // Finish the leap early instead of blinking out mid-pull.
                    lit=leap<1 && Route(beam,mouth,goal,face);
                    if(lit) { contact=goal; leap=1; }
                }
                if(lit) Shine(ore,lens,air,plain);
                if(ironPiece && !plain && age<.18f) Sparks();
                bool gritty=lit && !plain;
                spot.enabled=gritty;
                spot.transform.position=contact+face*.09f;
                spot.intensity=.25f*strength;

                float t=Clamp01(age/Travel);
                if(plain && t<.82f) piece.Straight(mouth,start+normal*.125f);
                chips[0].enabled=t<1 && (plain || (t>=.82f?Clear(mouth,lens,Bite):Route(piece,mouth,start,normal)));
                if(chips[0].enabled)
                {
                    float spin=seed*71;
                    var part=chips[0].transform;
                    part.rotation=Quaternion.Euler(spin+t*230,spin*2+t*95,t*130);
                    float u=Clamp01(t/.82f);
                    float swallow=InverseLerp(.82f,1,t);
                    part.position=t>=.82f?Vector3.Lerp(mouth,lens,swallow):piece.Return(u);
                    // The beam grinds it down on the way, until it fits the opening.
                    part.localScale=Vector3.one*(Lerp(radius,Bite,SmoothStep(0,1,InverseLerp(.35f,1,u)))*(1-SmoothStep(0,1,swallow)));
                }
                for(int i=1;i<=GritCount;i++)
                {
                    if(poses==null) chips[i].enabled=gritty;
                    if(!gritty) continue;
                    float u=Repeat(clock*(1.85f+.13f*(i%5))+i*.618f,1);
                    float spin=i*137+u*420;
                    var drift=eye.right*Sin(i*5)+eye.up*Cos(i*9);
                    var position=beam.Return(u)+drift*(.042f*4*u*(1-u));
                    var rotation=Quaternion.Euler(spin,spin*2,i*71);
                    var scale=new Vector3(1,.42f,.57f)*((.009f+.003f*(i%4))*strength);
                    if(poses!=null) poses[i-1]=Matrix4x4.TRS(position,rotation,scale);
                    else
                    {
                        var part=chips[i].transform;
                        part.SetPositionAndRotation(position,rotation);
                        part.localScale=scale;
                    }
                    Puff(position,.021f,new Color(.08f,.42f,.63f)*strength);
                }
                if(gritty && poses!=null)
                {
                    var draw=new RenderParams(grit) { shadowCastingMode=ShadowCastingMode.Off,
                        lightProbeUsage=LightProbeUsage.BlendProbes };
                    Graphics.RenderMeshInstanced(draw,shard,0,poses);
                }
                mesh.Clear();
                mesh.SetVertices(points);
                mesh.SetColors(colours);
                mesh.SetUVs(0,uv);
                mesh.SetTriangles(triangles,0);
            }

            // A swept tube covers the ribbon, its flicker and the largest chip.
            // Ignore only our own capsule when the hand retracts against a wall.
            readonly Collider[] overlaps=new Collider[8];
            readonly Collider pilot;
            bool Clear(Vector3 a,Vector3 b,float width)
            {
                int n=Physics.OverlapCapsuleNonAlloc(a,b,width,overlaps,Physics.DefaultRaycastLayers,QueryTriggerInteraction.Ignore);
                for(int i=0;i<n;i++) if(overlaps[i]!=pilot) return false;
                return true;
            }

            sealed class Path
            {
                internal readonly List<Vector3> samples=new(32);
                readonly List<float> lengths=new(32);

                internal readonly List<Vector3> way=new(4);
                internal void SetWay(IReadOnlyList<Vector3> points)
                {
                    way.Clear();
                    if(points!=null) for(int i=0;i<points.Count;i++) way.Add(points[i]);
                }

                internal void Begin(Vector3 mouth)
                {
                    samples.Clear();
                    lengths.Clear();
                    samples.Add(mouth);
                    lengths.Add(0);
                }

                internal bool Span(OrePull pull,Vector3 outward,Vector3 end,Vector3 inward)
                {
                    var a=samples[^1];
                    float arm=Min(.38f,Vector3.Distance(a,end)*.33f);
                    var b=a+outward*arm;
                    var c=end-inward*arm;
                    for(int i=1;i<=10;i++)
                    {
                        float u=i*.1f,v=1-u;
                        var p=v*v*v*a+3*v*v*u*b+3*v*u*u*c+u*u*u*end;
                        if(!pull.Clear(samples[^1],p,.09f)) return false;
                        lengths.Add(lengths[^1]+Vector3.Distance(samples[^1],p));
                        samples.Add(p);
                    }
                    return true;
                }

                // Five steps to a segment leave the beam room to waver.
                internal void Straight(Vector3 mouth,Vector3 end)
                {
                    Begin(mouth);
                    for(int i=0;i<=way.Count;i++)
                    {
                        var a=samples[^1];
                        var b=i<way.Count?way[i]:end;
                        for(int j=1;j<=5;j++)
                        {
                            var p=Vector3.Lerp(a,b,j*.2f);
                            lengths.Add(lengths[^1]+Vector3.Distance(samples[^1],p));
                            samples.Add(p);
                        }
                    }
                }

                internal Vector3 Return(float u)
                {
                    float d=lengths[^1]*(1-SmoothStep(0,1,u));
                    int i=1;
                    while(i<lengths.Count-1 && lengths[i]<d) i++;
                    return Vector3.Lerp(samples[i-1],samples[i],InverseLerp(lengths[i-1],lengths[i],d));
                }
            }

            readonly Path beam=new(), piece=new();
            bool Route(Path path,Vector3 mouth,Vector3 target,Vector3 surface)
            {
                var end=target+surface*.125f;
                var forward=rig.Root.forward;
                if(!Clear(end,target+surface*.04f,.035f)) return false;
                // A smooth span can stray outside Mining's clear straight
                // segments. Shorten the handles near a tight corner.
                bool Through(float handle)
                {
                    path.Begin(mouth);
                    var direction=forward;
                    var previous=mouth;
                    for(int i=0;i<path.way.Count;i++)
                    {
                        var next=i+1<path.way.Count?path.way[i+1]:end;
                        var tangent=(next-previous).normalized;
                        if(!path.Span(this,direction*handle,path.way[i],tangent*handle)) return false;
                        previous=path.way[i];
                        direction=tangent;
                    }
                    return path.Span(this,direction*handle,end,-surface*handle);
                }
                if(path.way.Count>0) return Through(1) || Through(.22f) || Through(0);
                var chord=end-mouth;
                var middle=mouth+chord*.5f;
                // Keep a little arch on open runs. A fragment can still be
                // in flight when the moving hand needs a fresh detour.
                bool Via(Vector3 bend)
                {
                    path.Begin(mouth);
                    var tangent=chord.normalized;
                    return path.Span(this,forward,bend,tangent) && path.Span(this,tangent,end,-surface);
                }
                return Via(middle+eye.up*.18f) || Through(.22f) || Through(0) || Via(middle+eye.up*.55f) ||
                     Via(middle+eye.up*.95f) || Via(middle-eye.right*.55f) || Via(middle+eye.right*.55f);
            }

            // Scatter from the broken face even as the beam seeks the next one.
            void Sparks()
            {
                var across=Vector3.Cross(normal,Abs(normal.y)<.95f?Vector3.up:Vector3.right).normalized;
                var along=Vector3.Cross(normal,across);
                var origin=start+normal*.025f;
                for(int i=0;i<22;i++)
                {
                    float angle=i*2.4f+seed%37;
                    float speed=1.1f+.26f*((i*5+seed)%8);
                    var velocity=(across*Cos(angle)+along*Sin(angle))*speed+normal*(.65f+.22f*(i%5));
                    float fade=1-SmoothStep(0,1,InverseLerp(.055f,.12f+.015f*(i%5),age));
                    var tip=origin+velocity*age+Vector3.down*(4.9f*age*age);
                    var tail=tip-(velocity+Vector3.down*(9.8f*age))*Min(age,.012f+.004f*(i%3));
                    var gold=new Color(5f,2.6f,.38f)*fade;
                    Line(tail,tip,.004f+.0015f*(i%3),gold);
                    Puff(tip,.012f,gold);
                }
            }

            void Shine(OreContact ore,Vector3 lens,float air,bool plain)
            {
                float p=ore.Progress;
                var at=contact+face*.016f;
                var ray=new Color(.19f,.76f,1)*strength;
                var ember=new Color(1,.26f,.055f)*strength;
                var across=Vector3.Cross(face,eye.up).normalized;
                var route=beam.samples;
                var previous=route[0];
                Line(lens,previous,.009f,ray*3.4f);
                for(int i=1;i<route.Count;i++)
                {
                    float u=(float)i/(route.Count-1);
                    float jitter=4*u*(1-u);
                    float bend=.019f*Sin(9*u+clock*7)+.011f*Sin(47*i+clock*28);
                    var next=route[i]+jitter*(eye.right*bend+eye.up*(.015f*Cos(23*i+clock*21)));
                    Line(previous,next,.034f,ray*(.32f*air));
                    Line(previous,next,.009f,ray*3.4f);
                    if(!iron && !plain && (i==route.Count-5 || i==route.Count-3))
                    {
                        float sign=i==route.Count-5?1:-1;
                        var fork=Vector3.Lerp(next,route[^1],.55f)+across*(sign*.105f);
                        if(Clear(next,fork,.008f) && Clear(fork,route[^1],.008f))
                        {
                            Line(next,fork,.005f,ray*1.4f);
                            Line(fork,route[^1],.004f,ray);
                        }
                    }
                    previous=next;
                }
                Line(previous,contact+face*.04f,.034f,ray*(.32f*air));
                Line(previous,contact+face*.04f,.009f,ray*3.4f);
                if(iron)
                {
                    // The last tenth of a second of a basic cut flashes white.
                    float heat=SmoothStep(0,1,InverseLerp(.78f,1,p));
                    Puff(at,.12f,ember*(1.2f+heat));
                    Puff(at,.046f+heat*.012f,new Color(5,2.8f,1.1f)*strength*(1+heat));
                    if(plain) return;

                    // Stagger four short flights, changing direction on each launch.
                    if(across.sqrMagnitude<.01f) across=eye.right;
                    for(int i=0;i<4;i++)
                    {
                        float flight=clock*9+i*.25f;
                        float u=Repeat(flight,1);
                        var way=Quaternion.AngleAxis(i*97+Floor(flight)*137.5f,face)*across;
                        var tip=at+way*(.025f+.075f*u)+face*(.026f*u);
                        var tint=new Color(5,2,.35f)*(strength*(1-u)*(1+heat));
                        Line(tip-way*(.014f+.012f*u),tip,.004f,tint);
                        Puff(tip,.006f,tint);
                    }
                    return;
                }
                Puff(at,.13f,ember*1.1f);
                Puff(at,.064f,new Color(4,1.6f,.55f)*strength);
                if(plain) return;
                for(int i=0;i<6;i++)
                {
                    var way=Quaternion.AngleAxis(i*60+15*Sin(i*17),face)*across;
                    var a=at;
                    for(int j=0;j<3;j++)
                    {
                        float grow=Clamp01(p*3.6f-j-i*.1f);
                        if(grow<=0) break;
                        var b=a+grow*(way*.036f+Vector3.Cross(way,face)*(.021f*Sin(7*i+4*j)));
                        if(!Clear(a,b,.009f)) break;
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
